using System.Text.Json;
using Microsoft.JSInterop;
using Payslip.Core;

namespace Payslip.App;

/// <summary>The saved data and its results, shared by all screens.</summary>
public class Store(IJSRuntime js)
{
    const string Key = "payslip-state";

    public AppState State { get; private set; } = new();
    public DateOnly Month { get; set; } = DateOnly.FromDateTime(Local(DateTime.UtcNow, Offset(js, null)));
    public bool DamagedData { get; private set; }

    /// <summary>What the phone's clock shows. The browser is asked, because .NET in the browser moves Israel's clock change in March a day too early,
    /// so DateTime.Now is an hour off from Thursday to Friday.</summary>
    public DateTime Time
    {
        get
        {
            var utc = DateTime.UtcNow;
            if (utc.Ticks / TimeSpan.TicksPerMinute is var minute && minute != offset.Minute) offset = (minute, Offset(js, null));
            return Local(utc, offset.Behind);
        }
    }
    (long Minute, int Behind) offset;

    static DateTime Local(DateTime utc, int behind) => WallClock(utc.AddMinutes(-behind));

    /// <summary>Minutes from the phone's time to UTC, now or at another time on its clock.</summary>
    static int Offset(IJSRuntime js, DateTime? time) => ((IJSInProcessRuntime)js).Invoke<int>("app.offset", time?.ToString("s"));

    /// <summary>What the last tap on the clock did, in words.</summary>
    public string? Notice
    {
        // Whatever it said about saving is not true yet.
        get => Unsaved ? T("ما انحفظ، يمكن التلفون مليان. فضّي مساحة وجرّب كمان مرة قبل ما تسكّر.", "Not saved, the phone may be full. Free some space and try again before you close the app.") : field;
        set
        {
            // No message before and none now, so a tap does not draw everything one time more.
            if (value is null && Notice is null) return;
            field = value;
            NeedsReading = false;
            Changed?.Invoke();
            if (value is not null) _ = Fade(++shown, value.Length);
        }
    }

    /// <summary>The message tells of a problem, so it stays until it is closed.</summary>
    public bool NeedsReading { get; private set; }

    /// <summary>The phone refused the last save, so the newest changes are only on the screen.</summary>
    public bool Unsaved { get; private set; }
    int shown;

    void Warn(string notice)
    {
        Notice = notice;
        NeedsReading = true;
        // The close button comes with it.
        Changed?.Invoke();
    }

    /// <summary>Takes the message away after the time it takes to read it. A newer one gets its own time, and one behind an open day or under a finger waits.</summary>
    async Task Fade(int message, int letters)
    {
        do await Task.Delay(4000 + 70 * letters);
        while (message == shown && await js.InvokeAsync<bool>("app.messageWaits"));
        if (message == shown && !NeedsReading) Notice = null;
    }

    /// <summary>Everything a change can touch, as it was before the change. A restore or a wipe replaces State itself.</summary>
    public record Snapshot(AppState State, List<Entry> Entries, List<Rest> Rests, HashSet<DateOnly> FreeDays, DateOnly? PayslipLater, DateTime? WorkingSince, DateTime? RestingSince);

    /// <summary>What Undo goes back to, and the screen that made the change. Only the last change can be undone.</summary>
    Snapshot? before;
    public string? UndoFrom { get; private set; }

    public Snapshot Now() => new(State, State.Entries.ToList(), State.Rests.ToList(), State.FreeDays.ToHashSet(), State.PayslipLater, State.WorkingSince, State.RestingSince);

    public void AllowUndo(Snapshot snapshot, string from) => (before, UndoFrom) = (snapshot, from);

    /// <summary>Tells what was saved, with a way back.</summary>
    public void Say(string notice, Snapshot undo, string from)
    {
        AllowUndo(undo, from);
        Notice = notice;
    }

    /// <summary>Copies a day's hours to every empty day in the list. Returns what went wrong, or null.</summary>
    public async Task<string?> AddDays(IEnumerable<DateOnly> dates, Entry pattern)
    {
        var was = Now();
        var added = dates.Where(d => State.Entries.All(e => e.Date != d)).Select(d => new Entry
        {
            Date = d, Start = pattern.Start, End = pattern.End, BreakMinutes = pattern.BreakMinutes, IsDayOff = pattern.IsDayOff, Planned = !pattern.IsDayOff,
        }).ToList();
        if (added.Count == 0) return T("كل هالأيام مسجلة من قبل.", "All these days are already saved.");
        State.Entries.AddRange(added);
        try
        {
            await Save();
        }
        catch (ArgumentException)
        {
            State.Entries = was.Entries;
            return T("ما تسجل إشي. في يوم عليه وردية بنفس الوقت، أو الاستراحة أطول من الوردية. غيّر الساعات.", "One of the days overlaps a saved shift, or the break is longer than the shift. Nothing was added.");
        }
        Say(added.Count == 1 ? SavedDay(added[0])
            : pattern.IsDayOff ? T($"تسجلت إجازة مدفوعة على {Arabic.Days(added.Count)}.", $"{added.Count} paid days off added.")
            : T($"تسجلت {Arabic.Shifts(added.Count)}، من {pattern.Start:HH:mm} لـ {pattern.End:HH:mm}.", $"{added.Count} shifts added, {pattern.Start:HH:mm} to {pattern.End:HH:mm}."), was, "days");
        return null;
    }

    /// <summary>The message about a day that was just saved.</summary>
    public string SavedDay(Entry e)
    {
        string money = e.IsDayOff ? "" : Worth(e.ToShift().Start);
        string what = e.IsDayOff ? T("إجازة مدفوعة", "paid day off") : T($"من {e.Start:HH:mm} لـ {e.End:HH:mm}", $"{e.Start:HH:mm} to {e.End:HH:mm}") + (money == "" ? "" : T("، ", ", ") + money);
        return T($"تسجل {DayName(e.Date.DayOfWeek)} {e.Date:d/M}: {what}.", $"Saved {DayName(e.Date.DayOfWeek)} {e.Date:d/M}: {what}.");
    }

    /// <summary>The pay of the saved shift that started then. Empty while the hourly pay is not known.</summary>
    public string Worth(DateTime start) => Pay(ResultFor(DateOnly.FromDateTime(start)).Single(p => p.Shift.Start == start)) is > 0 and var pay ? $"\u2066{Money(pay)}\u2069" : "";

    long tapped = -1000;

    /// <summary>True for the second half of a double tap, which would undo what the first one did, or answer the next question.</summary>
    public bool TooSoon()
    {
        long now = Environment.TickCount64, last = tapped;
        tapped = now;
        return now - last < 700;
    }

    /// <summary>Asks the phone to put the widget on the home screen. Returns how to do it by hand when it cannot, or null.</summary>
    public async Task<string?> AddWidget() => await js.InvokeAsync<bool>("app.addWidget") ? null
        : T("امسك مكان فاضي بالشاشة الرئيسية، اختار «الأدوات» (Widgets)، وبعدها «كاشف الراتب».", "Press and hold an empty spot on the home screen, choose Widgets, then كاشف الراتب.");

    public Task Undo()
    {
        GoBack(before!);
        Say(null);
        return Save();
    }

    void GoBack(Snapshot was)
    {
        (State, var entries, var rests, var free, var later, var working, var resting) = was;
        (State.Entries, State.Rests, State.FreeDays, State.PayslipLater, State.WorkingSince, State.RestingSince) = (entries, rests, free, later, working, resting);
        priced.Clear();
    }

    void ForgetUndo() => (before, UndoFrom) = (null, null);

    /// <summary>A message with nothing to undo.</summary>
    public void Say(string? notice)
    {
        ForgetUndo();
        Notice = notice;
    }

    /// <summary>Adds, changes or deletes a rest. Null means there was none, or none is left.</summary>
    public Task ChangeRest(Rest? old, Rest? now)
    {
        var was = Now();
        if (old is not null) State.Rests.Remove(old);
        if (now is not null) State.Rests.Add(now);
        Say(now is null ? T("انمسحت العطلة.", "The rest was deleted.") : T($"تسجلت العطلة من {When(now.From)} لحد {When(now.To)}.", $"Rest saved: {When(now.From)} to {When(now.To)}."), was, "rest");
        return Save();
    }

    /// <summary>Raised when something outside the current screen must redraw, such as the language.</summary>
    public event Action? Changed;

    /// <summary>For when only time has passed.</summary>
    public void Refresh() => Changed?.Invoke();

    public string T(string arabic, string english) => State.English ? english : arabic;

    public decimal Pay(ShiftPay s) => State.Pay(s);

    /// <summary>A shift that is still ahead is a plan, so it is not owed yet.</summary>
    public bool Worked(ShiftPay s) => s.Shift.End <= Time;

    /// <summary>Months already priced. Emptied by every save.</summary>
    readonly Dictionary<(int, int), List<ShiftPay>> priced = [];

    public List<ShiftPay> ResultFor(DateOnly month) =>
        priced.TryGetValue((month.Year, month.Month), out var known) ? known : priced[(month.Year, month.Month)] = State.Calculate(month);

    /// <summary>Everyone sees the welcome once, also someone who used the app before it had one. A running clock keeps counting behind it.</summary>
    public bool IsNew => !State.Greeted && !DamagedData;

    public async Task Load()
    {
        var json = await js.InvokeAsync<string?>("app.load", Key);
        if (json is null) return;
        try
        {
            Use(json);
        }
        catch (Exception)
        {
            // Whatever is wrong with it, the app must open. Keep the unreadable copy, so the next save does not wipe it.
            DamagedData = true;
            try
            {
                await js.InvokeVoidAsync("localStorage.setItem", Key + "-damaged", json);
            }
            catch (JSException)
            {
                // No room for a second copy.
            }
        }
    }

    public async Task Save()
    {
        State.Validate();
        priced.Clear();
        try
        {
            await js.InvokeVoidAsync("app.store", Key, Export());
            Unsaved = false;
        }
        catch (JSException)
        {
            Unsaved = true;
            Changed?.Invoke();
            return;
        }
        await js.InvokeVoidAsync("app.showOnWidget", State.WorkingSince?.ToString("s"), State.RestingSince?.ToString("s"), State.English,
            LastShift(Time) is { } last ? T($"تسجل {last.Start:d/M}: {last.Start:HH:mm} لـ {last.End:HH:mm}", $"Saved {last.Start:d/M}: {last.Start:HH:mm} to {last.End:HH:mm}") : "");
        Changed?.Invoke();
    }

    /// <summary>One tap starts the day, the next one ends it and saves the shift.</summary>
    public async Task ToggleShift(DateTime now)
    {
        var was = Now();
        Say(null);
        if (State.WorkingSince is not { } running)
        {
            State.WorkingSince = Second(now);
            Notice = EndRest(now);
            if (Notice is not null) AllowUndo(was, "clock");
            await Save();
            return;
        }
        AllowUndo(was, "clock");

        State.WorkingSince = null;
        // The clock counts from the second of the tap. Shifts are saved in whole minutes.
        var start = Minute(running);
        now = Minute(now);
        var length = now - start;
        string day = DayName(start.DayOfWeek), times = T($"{start:HH:mm} لـ {now:HH:mm}", $"{start:HH:mm} to {now:HH:mm}");
        if (length < TimeSpan.Zero)
        {
            Warn(ClockWentBack(start, now));
        }
        else if (length < TimeSpan.FromMinutes(1))
        {
            Notice = T("أقل من دقيقة، فما تسجل إشي.", "Under a minute, so nothing was saved.");
        }
        else if (length > TimeSpan.FromHours(24))
        {
            Warn(T($"ما تسجلت، لأنها أكتر من 24 ساعة.\nبلشت {day} {start:d/M} الساعة {start:HH:mm}. سجلها من التقويم.", $"Not saved, because it is over 24 hours.\nIt started on {day} {start:d/M} at {start:HH:mm}. Add it in the calendar."));
        }
        else
        {
            var (entry, planned) = State.AddWorked(start, now);
            int pause = entry.BreakMinutes;
            try
            {
                await Save();
                string money = Worth(start), saved = T($"تسجلت وردية {day}", $"{day} shift saved") + (money == "" ? "" : ": " + money) + "\n";
                bool tooLong = length > AppState.LongShift;
                saved += tooLong ? T("نسيت العدّاد شغال؟ عدّل وقت النهاية من التقويم.", "Forgot the clock? Change the end in the calendar.")
                    : times + (pause > 0 ? T($"، {Arabic.Break(pause)}", $", {pause}-minute break") : "");
                if (planned.Count > 0)
                {
                    string old = string.Join(T("، ", ", "), planned.Select(e => T($"{e.Start:HH:mm} لـ {e.End:HH:mm}", $"{e.Start:HH:mm} to {e.End:HH:mm}")));
                    saved += "\n" + T($"بدل الوردية اللي كانت مسجلة: {old}", $"Replaces what you had planned: {old}");
                }
                if (was.Entries.Any(e => e.IsDayOff && e.Date == entry.Date)) saved += "\n" + T("بدل الإجازة اللي كانت مسجلة.", "Replaces the day off you had saved.");
                string clocks = ClocksChanged(start, now);
                if (clocks != "") saved += "\n" + clocks;
                if (tooLong || clocks != "") Warn(saved);
                else Notice = saved;
                return;
            }
            catch (ArgumentException)
            {
                State.Entries = was.Entries;
                Warn(T($"ما تسجلت: {day} {times}.\nفي وردية تانية مسجلة بنفس الوقت. عدّلها من التقويم.", $"Not saved: there is already a shift at that time.\nThis one was {day}, {times}. Change the saved one in the calendar."));
            }
        }
        await Save();
    }

    /// <summary>Times the weekly rest. The pay still follows the hour in the contract, not this clock.</summary>
    public Task ToggleRest(DateTime now)
    {
        var was = Now();
        Say(null);
        if (State.RestingSince is not null)
        {
            Notice = EndRest(now);
            AllowUndo(was, "clock");
        }
        else if (State.WorkingSince is null)
        {
            State.RestingSince = Second(now);
            // The clock on the screen already shows that it started.
            AllowUndo(was, "clock");
        }
        else Notice = T("خلّص الشغل أول، وبعدها بلش العطلة.", "End your day first, then start the rest.");
        return Save();
    }

    string? EndRest(DateTime now)
    {
        if (State.RestingSince is not { } start) return null;
        State.RestingSince = null;
        var rest = new Rest(Minute(start), Minute(now));
        if (rest.From > rest.To) return ClockWentBack(rest.From, rest.To);
        if (rest.From == rest.To) return T("العطلة أقل من دقيقة، فما سجلناها.", "The rest was under a minute, so it was not saved.");
        State.Rests.Add(rest);
        // A shift added by hand meanwhile makes it shorter.
        rest = State.RealRests().FirstOrDefault(r => r.Saved == rest).Real;
        if (rest is null) return null;
        if (rest.To > rest.From.AddDays(7)) return T("تسجلت العطلة.", "Rest saved.") + " " + RestLength(rest);
        int minutes = (int)(rest.To - rest.From).TotalMinutes, missing = LaborRules.RestHours * 60 - minutes;
        return T($"تسجلت العطلة: {Arabic.Hours(minutes)}", $"Rest saved: {Clock(minutes)} hours")
            + (missing > 0 ? "\n" + T($"القانون بيعطيك 36 ورا بعض، ناقصك {Clock(missing)}", $"The law gives 36 in a row, so you are {Clock(missing)} short") : "");
    }

    string ClockWentBack(DateTime start, DateTime now) =>
        T($"البداية {start:d/M HH:mm}، وساعة التلفون هلأ {now:d/M HH:mm}. ما تسجل إشي. تأكد من ساعة التلفون.", $"It started {start:d/M HH:mm}, but the phone's clock says {now:d/M HH:mm}. Nothing was saved. Check the phone's clock.");

    public string RestLength(Rest rest)
    {
        int minutes = (int)(rest.To - rest.From).TotalMinutes, missing = LaborRules.RestHours * 60 - minutes;
        if (rest.To > rest.From.AddDays(7)) return T("أكتر من أسبوع. نسيت العدّاد شغال؟ عدّل الأوقات من يومها بالتقويم.", "That is over a week. Was the clock left running? Change the times on its day in the calendar.");
        return missing > 0
            ? T($"ارتحت {Arabic.Hours(minutes)}. القانون بيعطيك 36 ورا بعض، يعني ناقصك {Clock(missing)}.", $"You rested {Clock(minutes)} hours. The law gives 36 in a row, so you are {Clock(missing)} short.")
            : T($"ارتحت {Arabic.Hours(minutes)}. تمام، القانون بيعطيك 36.", $"You rested {Clock(minutes)} hours. Good, the law gives 36.");
    }

    public string When(DateTime t) => $"{DayName(t.DayOfWeek)} {t:HH:mm}";

    /// <summary>For someone who forgot to tap on time: moves the start of the running clock.</summary>
    public Task MoveStart(TimeOnly time, DateTime now)
    {
        if ((State.WorkingSince ?? State.RestingSince) is not { } old) return Task.CompletedTask;
        if (AppState.MovedStart(old, time, now, State.WorkingSince is null) is not { } moved)
        {
            Say(NotYet(time));
            return Task.CompletedTask;
        }
        if (UndoFrom != "clock") Say(null);
        if (State.WorkingSince is { } work)
        {
            State.WorkingSince = moved;
            // The rest that ended when this shift started moves with it.
            State.Rests = State.Rests.Select(r => r.To == Minute(work) && r.From < moved ? r with { To = moved } : r).ToList();
        }
        else State.RestingSince = moved;
        return Save();
    }

    public string NotYet(TimeOnly time) => T($"الساعة {time:HH:mm} لسا ما إجت. حط وقت قبل هلأ.", $"{time:HH:mm} has not come yet. Set a time before now.");

    public Task CancelClock()
    {
        // Cancelling a shift also brings back the rest it ended.
        var was = Now();
        var rest = State.WorkingSince is { } work ? State.Rests.Find(r => r.To == Minute(work)) : null;
        if (rest is not null) State.Rests.Remove(rest);
        (State.WorkingSince, State.RestingSince) = (null, rest?.From);
        Say(rest is null ? T("انلغى، وما تسجل إشي.", "Cancelled, nothing was saved.") : T("انلغى، ورجعت العطلة تعدّ.", "Cancelled, your rest goes on."), was, "clock");
        return Save();
    }

    bool readingWidget;

    /// <summary>Saves what was tapped on the home screen widget while the app was closed. The open day is saved first.</summary>
    public async Task<bool> ReadWidget(Func<Task>? first = null)
    {
        // Two calls at once would save the same tap twice.
        if (readingWidget) return false;
        readingWidget = true;
        try
        {
            var taps = await js.InvokeAsync<string[]>("app.widgetTaps");
            if (taps.Length == 0) return false;
            if (first is not null) await first();
            var notices = new List<string>();
            bool problem = false;
            foreach (string tap in taps)
            {
                var was = Now();
                var time = DateTime.Parse(tap[(tap.IndexOf(' ') + 1)..], System.Globalization.CultureInfo.InvariantCulture);
                await (tap.StartsWith("shift") ? ToggleShift(time) : ToggleRest(time));
                if (Unsaved)
                {
                    // The tap stays on the widget's list for the next try, so it must not count here as well.
                    GoBack(was);
                    Say(null);
                    return true;
                }
                await js.InvokeVoidAsync("app.widgetTapSaved");
                if (Notice is not null) notices.Add(Notice);
                problem |= NeedsReading;
            }
            // Undo takes back the last tap, so it is not offered beside the message of another one.
            if (notices.Count > 1 || notices.Count == 1 && Notice is null) Say(string.Join("\n", notices));
            else Notice = notices.FirstOrDefault();
            if (problem) Warn(Notice!);
            return true;
        }
        finally
        {
            readingWidget = false;
        }
    }

    /// <summary>The days of this month that were rest, at least in part. All at once, because finding the real rests reads every saved shift.</summary>
    public HashSet<DateOnly> RestedDays(DateOnly month)
    {
        var now = Time;
        var first = new DateOnly(month.Year, month.Month, 1);
        var rests = State.RealRests(first.ToDateTime(default), first.AddMonths(1).ToDateTime(default)).ToList();
        return Enumerable.Range(0, DateTime.DaysInMonth(month.Year, month.Month)).Select(first.AddDays).Where(date =>
        {
            DateTime from = date.ToDateTime(default), to = from.AddDays(1);
            return rests.Any(r => r.Real.From < to && from < r.Real.To) || State.RestingSince < to && from <= now;
        }).ToHashSet();
    }

    /// <summary>Changes a term of the work, and tells when past months are now worth something else.</summary>
    public void ChangeTerm(Action change)
    {
        // The snapshot shares the state itself, and here the state is what changes.
        var was = Now() with { State = JsonSerializer.Deserialize(Export(), StateJson.Default.AppState)! };
        decimal paid = PastPay();
        change();
        if (PastPay() != paid) Say(T("تغيّر الحساب بالشهور القديمة كمان.", "The pay of past months changed too."), was, "terms");
    }

    decimal PastPay() => State.Calculate(State.Entries).Where(p => p.Shift.Start < new DateTime(Time.Year, Time.Month, 1)).Sum(Pay);

    public Shift? LastShift(DateTime now) => State.Entries.Where(e => !e.IsDayOff).Select(e => e.ToShift()).Where(s => s.End <= now).MaxBy(s => s.End);

    /// <summary>What the running shift would be worth if it ended now, with the same break it would be saved with. Null in its first minute, and when it overlaps a saved shift.</summary>
    public ShiftPay? LivePay(DateTime now)
    {
        if (State.WorkingSince is not { } running || Minute(running) is var start && Minute(now) <= start || now - start > TimeSpan.FromHours(24)) return null;
        // Only this week can change the rate, and this runs again every minute.
        // The running shift replaces a planned one and a day off, as it will when it ends.
        var near = State.Entries.Where(e => Math.Abs(e.Date.DayNumber - DateOnly.FromDateTime(start).DayNumber) <= 7 && !(e.Planned && e.ToShift() is var s && s.Start < now && start < s.End)
            && !(e.IsDayOff && e.Date == DateOnly.FromDateTime(start))).ToList();
        near.Add(new Entry { Date = DateOnly.FromDateTime(start), Start = TimeOnly.FromDateTime(start), End = TimeOnly.FromDateTime(now), BreakMinutes = State.UsualBreak(Minute(now) - start) });
        try
        {
            return State.Calculate(near).Single(p => p.Shift.Start == start);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    /// <summary>A shift is as long as its two hours say, so on a night when the clocks change its end has to be moved by hand.</summary>
    public string ClocksChanged(DateTime start, DateTime end) => Offset(js, end) - Offset(js, start) is not 0 and var later
        ? T($"بهالليلة تغيّرت الساعة، فاشتغلت ساعة {(later > 0 ? "زيادة" : "أقل")}. عدّل وقت النهاية.", $"The clocks changed this night, so you worked an hour {(later > 0 ? "more" : "less")}. Adjust the end time.") : "";

    static DateTime Second(DateTime t) => WallClock(t.AddTicks(-(t.Ticks % TimeSpan.TicksPerSecond)));
    static DateTime Minute(DateTime t) => WallClock(t.AddTicks(-(t.Ticks % TimeSpan.TicksPerMinute)));

    // Saved without a time zone, so 16:00 stays 16:00 after the clocks change.
    static DateTime WallClock(DateTime t) => DateTime.SpecifyKind(t, DateTimeKind.Unspecified);

    public string Export() => JsonSerializer.Serialize(State, StateJson.Default.AppState);

    /// <summary>Replaces everything with a backup. Throws and changes nothing if the backup is not valid.</summary>
    public Task Restore(string json)
    {
        var was = Now();
        Use(json);
        DamagedData = false;
        // A backup from before the welcome must not bring it up again.
        State.Greeted = true;
        Say(T($"رجعت البيانات. الأيام المسجلة: {State.Entries.Count}.", $"Restored. Days saved: {State.Entries.Count}."), was, "all");
        // It replaced everything, so the way back does not fade.
        NeedsReading = true;
        return Save();
    }

    public async Task Clear()
    {
        var was = Now();
        State = new AppState { English = State.English, Greeted = true };
        await js.InvokeVoidAsync("app.forget");
        DamagedData = false;
        Say(T("انمسح كل شي.", "Everything was deleted."), was, "all");
        NeedsReading = true;
        await Save();
    }

    void Use(string json)
    {
        var loaded = JsonSerializer.Deserialize(json, StateJson.Default.AppState) ?? throw new JsonException();
        if (loaded.Entries is null || loaded.Slips is null || loaded.Rests is null || loaded.OldRates is null || loaded.FreeDays is null) throw new JsonException();
        if (loaded.Entries.Contains(null!) || loaded.Rests.Contains(null!) || loaded.OldRates.Contains(null!)) throw new JsonException();
        // Before the checks, so an old payslip goes through them too.
        loaded.MoveOldPayslip();
        foreach (string key in loaded.Slips.Keys.ToList())
        {
            var slip = loaded.Slips[key] ??= new Slip();
            // The pages need every percent, and nothing else.
            slip.Hours = AppState.Percents.ToDictionary(p => p, p => slip.Hours?.GetValueOrDefault(p) ?? 0);
        }
        loaded.CheckLimits();
        loaded.AgreedRate = Math.Clamp(loaded.AgreedRate, 0, AppState.HighestRate);
        if (loaded.RestEnd is { } end) loaded.RestEnd = Math.Clamp(end, 1440, 3 * 1440 - 1);
        if (loaded.WorkingSince is { } work) loaded.WorkingSince = WallClock(work);
        if (loaded.RestingSince is { } resting) loaded.RestingSince = WallClock(resting);
        loaded.Rests = loaded.Rests.Select(r => new Rest(WallClock(r.From), WallClock(r.To))).ToList();
        loaded.Validate();
        State = loaded;
        ForgetUndo();
        priced.Clear();
    }

    static readonly string[] ArabicDays = ["الأحد", "الاثنين", "الثلاثاء", "الأربعاء", "الخميس", "الجمعة", "السبت"];
    static readonly string[] ArabicMonths = ["كانون ثاني", "شباط", "آذار", "نيسان", "أيار", "حزيران", "تموز", "آب", "أيلول", "تشرين أول", "تشرين ثاني", "كانون أول"];

    static readonly string[] ShortArabicDays = ["أحد", "اثن", "ثلا", "أرب", "خمي", "جمع", "سبت"];

    public string ShortDay(DayOfWeek d) => T(ShortArabicDays[(int)d], d.ToString()[..3]);
    public string DayName(DayOfWeek d) => T(ArabicDays[(int)d], d.ToString());
    public string MonthName(DateOnly m) => T($"{ArabicMonths[m.Month - 1]} {m.Year}", m.ToString("MMMM yyyy"));

    public static string Money(decimal amount) => "₪" + amount.ToString("N2");
    public static string Clock(int minutes) => $"{minutes / 60}:{minutes % 60:00}";

    /// <summary>The style class with the color of this percent, the same on the clock, in the receipts and in the payslip table.</summary>
    public static string PayColor(int percent) => percent switch { 100 => "normal", 125 => "extra", _ => "high" };

    /// <summary>Says so when the month is not in the year of the deduction rates. Null when it is.</summary>
    public string? OtherTaxYear(int year) => year == TaxRules.Year ? null : TaxRules.KnowsIncomeTax(year)
        ? T($"ضريبة الدخل بـ{year} زي {TaxRules.Year}. التأمين والتقاعد لسا بأرقام {TaxRules.Year}، وممكن يفرقوا شوي.", $"Income tax in {year} is the same as in {TaxRules.Year}. Insurance and pension still use {TaxRules.Year} numbers and may differ a little.")
        : T($"الخصومات محسوبة بأرقام {TaxRules.Year}، مش {year}. ممكن يطلع فرق.", $"Deductions use {TaxRules.Year} numbers, not {year}. Expect a difference.");

    public string RateMeaning(int percent) => percent switch
    {
        100 => T("ساعات عادية", "Normal hours"),
        125 => T("أول ساعتين إضافي", "First 2 overtime hours"),
        150 => T("إضافي بعد أول ساعتين، أو شغل بالعطلة", "Overtime after the first 2 hours, or work in your weekly rest"),
        175 => T("أول ساعتين إضافي بالعطلة", "First 2 overtime hours, in your weekly rest"),
        _ => T("إضافي بالعطلة، بعد أول ساعتين", "Overtime after the first 2 hours, in your weekly rest"),
    };

    public string LimitReason(ShiftPay s)
    {
        string hours = Clock(s.DailyLimit);
        if (s.DailyLimit != LaborRules.NightDay)
            return T($"الإضافي ببلش بعد {hours} ساعات.", $"Overtime starts after {hours} hours.");
        return s.IsNight
            ? T("وردية ليل: الإضافي ببلش بعد 7 ساعات.", "Night shift: overtime starts after 7 hours.")
            : s.Shift.Start.AddDays(1).DayOfWeek != State.RestDay ? T("في وردية ليل بهاليوم: الإضافي ببلش بعد 7 ساعات.", "There is a night shift on this day: overtime starts after 7 hours.")
            : T("يوم قبل العطلة: الإضافي ببلش بعد 7 ساعات.", "Day before your rest: overtime starts after 7 hours.");
    }

    public string PartReason(PayPart p)
    {
        if (p is { IsRest: true, Overtime: Overtime.None }) return T("شغل بوقت العطلة", "Work in your weekly rest");
        bool firstTwo = p.Percent is 125 or 175;
        string why = p.Overtime switch
        {
            Overtime.None => T("ساعات عادية", "Normal hours"),
            Overtime.Daily when firstTwo => T("إضافي، أول ساعتين", "Overtime, first 2 hours"),
            Overtime.Daily => T("إضافي، بعد أول ساعتين", "Overtime, after the first 2 hours"),
            _ when firstTwo => T("فوق 42 ساعة بالأسبوع، أول ساعتين", "Over 42 hours this week, first 2 hours"),
            _ => T("فوق 42 ساعة بالأسبوع، بعد أول ساعتين", "Over 42 hours this week, after the first 2"),
        };
        return p.IsRest ? why + T("، بوقت العطلة", ", in your weekly rest") : why;
    }
}
