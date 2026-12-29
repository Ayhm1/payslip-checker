using System.Text.Json;
using Microsoft.JSInterop;
using Payslip.Core;

namespace Payslip.App;

/// <summary>The saved data and its results, shared by all screens.</summary>
public class Store(IJSRuntime js)
{
    const string Key = "payslip-state";

    public AppState State { get; private set; } = new();
    public DateOnly Month { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    public bool DamagedData { get; private set; }

    /// <summary>What the last tap on the clock did, in words.</summary>
    public string? Notice
    {
        get;
        set
        {
            field = value;
            NeedsReading = false;
            Changed?.Invoke();
            if (value is not null) _ = Fade(++shown, value.Length);
        }
    }

    /// <summary>The message tells of a problem, so it stays until it is closed.</summary>
    public bool NeedsReading { get; private set; }
    int shown;

    void Warn(string notice)
    {
        Notice = notice;
        NeedsReading = true;
    }

    /// <summary>Takes the message away after the time it takes to read it. A newer one gets its own time.</summary>
    async Task Fade(int message, int letters)
    {
        await Task.Delay(4000 + 70 * letters);
        if (message == shown && !NeedsReading) Notice = null;
    }

    /// <summary>Everything a change can touch, as it was before the change. A restore or a wipe replaces State itself.</summary>
    public record Snapshot(AppState State, List<Entry> Entries, List<Rest> Rests, DateTime? WorkingSince, DateTime? RestingSince);

    /// <summary>What Undo goes back to, and the screen that made the change. Only the last change can be undone.</summary>
    Snapshot? before;
    public string? UndoFrom { get; private set; }

    public Snapshot Now() => new(State, State.Entries.ToList(), State.Rests.ToList(), State.WorkingSince, State.RestingSince);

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
            return T("في يوم وقته بيتداخل مع وردية مسجلة، أو الاستراحة أطول من الوردية. ما ضفنا إشي.", "One of the days overlaps a saved shift, or the break is longer than the shift. Nothing was added.");
        }
        string what = pattern.IsDayOff ? T("إجازة مدفوعة", "paid day off") : T($"من {pattern.Start:HH:mm} لـ {pattern.End:HH:mm}", $"{pattern.Start:HH:mm} to {pattern.End:HH:mm}");
        Say(added.Count == 1 ? T($"تسجل {DayName(added[0].Date.DayOfWeek)} {added[0].Date:d/M}: {what}.", $"Saved {DayName(added[0].Date.DayOfWeek)} {added[0].Date:d/M}: {what}.")
            : pattern.IsDayOff ? T($"عدد الأيام اللي انضافت: {added.Count}، {what}.", $"Days added: {added.Count}, {what}.")
            : T($"عدد الورديات اللي انضافت: {added.Count}، {what}.", $"Shifts added: {added.Count}, {what}."), was, "days");
        return null;
    }

    public Task Undo()
    {
        GoBack();
        Say(null);
        return Save();
    }

    void GoBack()
    {
        (State, var entries, var rests, var working, var resting) = before!;
        (State.Entries, State.Rests, State.WorkingSince, State.RestingSince) = (entries, rests, working, resting);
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
        Say(now is null ? T("انمسحت العطلة.", "The rest was deleted.") : T($"تسجلت العطلة من {When(now.From)} لـ {When(now.To)}.", $"Rest saved: {When(now.From)} to {When(now.To)}."), was, "rest");
        return Save();
    }

    /// <summary>Raised when something outside the current screen must redraw, such as the language.</summary>
    public event Action? Changed;

    public string T(string arabic, string english) => State.English ? english : arabic;

    public decimal Pay(ShiftPay s) => State.Pay(s);

    /// <summary>A shift that is still ahead is a plan, so it is not owed yet.</summary>
    public static bool Worked(ShiftPay s) => s.Shift.End <= DateTime.Now;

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
            await js.InvokeVoidAsync("localStorage.setItem", Key + "-damaged", json);
            DamagedData = true;
        }
    }

    public async Task Save()
    {
        State.Validate();
        priced.Clear();
        await js.InvokeVoidAsync("app.store", Key, Export());
        await js.InvokeVoidAsync("app.showOnWidget", State.WorkingSince?.ToString("s"), State.RestingSince?.ToString("s"), State.English,
            LastShift(DateTime.Now) is { } last ? T($"تسجل {last.Start:d/M}: {last.Start:HH:mm} لـ {last.End:HH:mm}", $"Saved {last.Start:d/M}: {last.Start:HH:mm} to {last.End:HH:mm}") : "");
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
        string times = T($"{DayName(start.DayOfWeek)} {start:d/M} من {start:HH:mm} لـ {now:HH:mm}", $"{DayName(start.DayOfWeek)} {start:d/M}, {start:HH:mm}–{now:HH:mm}");
        if (length < TimeSpan.FromMinutes(1))
        {
            Notice = T("أقل من دقيقة، فما تسجل إشي.", "Under a minute, so nothing was saved.");
        }
        else if (length > TimeSpan.FromHours(24))
        {
            Warn(T($"العداد شغال من {start:d/M HH:mm}، أكتر من 24 ساعة. سجل الوردية بإيدك من التقويم.", $"The clock has run since {start:d/M HH:mm}, over 24 hours. Add the shift yourself in the calendar."));
        }
        else
        {
            var (entry, planned) = State.AddWorked(start, now);
            int pause = entry.BreakMinutes;
            try
            {
                await Save();
                string saved = T($"تسجلت: {times}{(pause > 0 ? $"، استراحة {pause} دقيقة" : "")}.", $"Saved: {times}{(pause > 0 ? $", {pause}-minute break" : "")}.");
                bool tooLong = length > TimeSpan.FromHours(14);
                if (tooLong) saved += "\n" + T($"المدة {Clock((int)length.TotalMinutes)} ساعة. نسيت العدّاد شغال؟", $"That is {Clock((int)length.TotalMinutes)} hours. Was the clock left running?");
                if (planned.Count > 0)
                {
                    string old = string.Join(", ", planned.Select(e => T($"من {e.Start:HH:mm} لـ {e.End:HH:mm}", $"{e.Start:HH:mm}–{e.End:HH:mm}")));
                    saved += "\n" + T($"بدّلت الوردية اللي كانت مسجلة {old}.", $"It replaced the saved shift {old}.");
                }
                if (tooLong) Warn(saved);
                else Notice = saved;
                return;
            }
            catch (ArgumentException)
            {
                State.Entries = was.Entries;
                Warn(T($"في وردية مسجلة بنفس الوقت ({times})، فما سجلنا هاي.", $"Another shift is already saved at that time ({times}), so this one was not."));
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
        else Notice = T("خلص اليوم أول، وبعدها بلش العطلة.", "End your day first, then start the rest.");
        return Save();
    }

    string? EndRest(DateTime now)
    {
        if (State.RestingSince is not { } start) return null;
        State.RestingSince = null;
        var rest = new Rest(Minute(start), Minute(now));
        if (rest.From >= rest.To) return T("العطلة أقل من دقيقة، فما سجلناها.", "The rest was under a minute, so it was not saved.");
        State.Rests.Add(rest);
        // A shift added by hand meanwhile makes it shorter.
        rest = State.RealRests().FirstOrDefault(r => r.Saved == rest).Real;
        if (rest is null) return null;
        int minutes = (int)(rest.To - rest.From).TotalMinutes, missing = LaborRules.RestHours * 60 - minutes;
        if (missing <= 0 && rest.To <= rest.From.AddDays(7)) return T($"تسجلت العطلة: {Clock(minutes)} ساعة.", $"Rest saved: {Clock(minutes)} hours.");
        return T("تسجلت العطلة.", "Rest saved.") + " " + RestLength(rest);
    }

    public string RestLength(Rest rest)
    {
        int minutes = (int)(rest.To - rest.From).TotalMinutes, missing = LaborRules.RestHours * 60 - minutes;
        if (rest.To > rest.From.AddDays(7)) return T("أكتر من أسبوع. نسيت العدّاد شغال؟ عدّل الأوقات من يومها بالتقويم.", "That is over a week. Was the clock left running? Change the times on its day in the calendar.");
        return missing > 0
            ? T($"ارتحت {Clock(minutes)} ساعة. القانون بيعطيك 36 ورا بعض، يعني ناقصك {Clock(missing)}.", $"You rested {Clock(minutes)} hours. The law gives 36 in a row, so {Clock(missing)} are missing.")
            : T($"ارتحت {Clock(minutes)} ساعة. تمام، القانون بيعطيك 36.", $"You rested {Clock(minutes)} hours. Good, the law gives 36.");
    }

    public string When(DateTime t) => $"{DayName(t.DayOfWeek)} {t:HH:mm}";

    /// <summary>For someone who forgot to tap on time: moves the start of the running clock.</summary>
    public Task MoveStart(TimeOnly time, DateTime now)
    {
        // Nearest to the old start, so 01:00 instead of 22:00 is the next day and not the one before.
        DateTime Moved(DateTime start) => new[] { -1, 0, 1 }.Select(d => start.Date.AddDays(d) + time.ToTimeSpan()).Where(t => t <= now).DefaultIfEmpty(now).MinBy(t => (t - start).Duration());
        if (UndoFrom != "clock") Say(null);
        if (State.WorkingSince is { } work)
        {
            var moved = Moved(work);
            State.WorkingSince = moved;
            // The rest that ended when this shift started moves with it.
            State.Rests = State.Rests.Select(r => r.To == Minute(work) && r.From < moved ? r with { To = moved } : r).ToList();
        }
        else if (State.RestingSince is { } rest) State.RestingSince = Moved(rest);
        return Save();
    }

    public Task CancelClock()
    {
        // Cancelling a shift that was only just started also brings back the rest it ended.
        var was = Now();
        if (UndoFrom == "clock" && State.WorkingSince is not null && before!.WorkingSince is null) GoBack();
        else State.WorkingSince = State.RestingSince = null;
        AllowUndo(was, "clock");
        Notice = T("انلغى العدّاد وما تسجل إشي.", "The clock was cancelled and nothing was saved.");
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
                var time = DateTime.Parse(tap[(tap.IndexOf(' ') + 1)..], System.Globalization.CultureInfo.InvariantCulture);
                await (tap.StartsWith("shift") ? ToggleShift(time) : ToggleRest(time));
                await js.InvokeVoidAsync("app.widgetTapSaved");
                if (Notice is not null) notices.Add(Notice);
                problem |= NeedsReading;
            }
            // Undo takes back one tap, so it is not offered beside the messages of several.
            if (notices.Count > 1) Say(string.Join("\n", notices));
            else Notice = notices.FirstOrDefault();
            if (problem) Warn(Notice!);
            return true;
        }
        finally
        {
            readingWidget = false;
        }
    }

    /// <summary>Some part of the day was rest.</summary>
    public bool Rested(DateOnly date)
    {
        DateTime from = date.ToDateTime(default), to = from.AddDays(1);
        return State.RealRests().Any(r => r.Real.From < to && from < r.Real.To) || State.RestingSince < to && from <= DateTime.Now;
    }

    public Shift? LastShift(DateTime now) => State.Entries.Where(e => !e.IsDayOff).Select(e => e.ToShift()).Where(s => s.End <= now).MaxBy(s => s.End);

    /// <summary>What the running shift is worth so far, before any break. Null in its first minute.</summary>
    public ShiftPay? LivePay(DateTime now)
    {
        if (State.WorkingSince is not { } running || Minute(running) is var start && Minute(now) <= start || now - start > TimeSpan.FromHours(24)) return null;
        // Only this week can change the rate, and this runs again every minute.
        // The running shift replaces a planned one, as it will when it ends.
        var near = State.Entries.Where(e => Math.Abs(e.Date.DayNumber - DateOnly.FromDateTime(start).DayNumber) <= 7 && !(e.Planned && e.ToShift() is var s && s.Start < now && start < s.End)).ToList();
        near.Add(new Entry { Date = DateOnly.FromDateTime(start), Start = TimeOnly.FromDateTime(start), End = TimeOnly.FromDateTime(now), BreakMinutes = 0 });
        try
        {
            return State.Calculate(near).Single(p => p.Shift.Start == start);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    static DateTime Second(DateTime t) => WallClock(t.AddTicks(-(t.Ticks % TimeSpan.TicksPerSecond)));
    static DateTime Minute(DateTime t) => WallClock(t.AddTicks(-(t.Ticks % TimeSpan.TicksPerMinute)));

    // Saved without a time zone, so 16:00 stays 16:00 after the clocks change.
    static DateTime WallClock(DateTime t) => DateTime.SpecifyKind(t, DateTimeKind.Unspecified);

    public string Export() => JsonSerializer.Serialize(State);

    /// <summary>Replaces everything with a backup. Throws and changes nothing if the backup is not valid.</summary>
    public Task Restore(string json)
    {
        var was = Now();
        Use(json);
        DamagedData = false;
        // A backup from before the welcome must not bring it up again.
        State.Greeted = true;
        Say(T($"رجعت البيانات. الأيام المسجلة: {State.Entries.Count}.", $"Restored. Days saved: {State.Entries.Count}."), was, "all");
        return Save();
    }

    public Task Clear()
    {
        var was = Now();
        State = new AppState { English = State.English, Greeted = true };
        Say(T("انمسح كل شي.", "Everything was deleted."), was, "all");
        return Save();
    }

    void Use(string json)
    {
        var loaded = JsonSerializer.Deserialize<AppState>(json) ?? throw new JsonException();
        if (loaded.Entries is null || loaded.Slips is null || loaded.Rests is null || loaded.OldRates is null) throw new JsonException();
        if (loaded.Entries.Contains(null!) || loaded.Rests.Contains(null!) || loaded.OldRates.Contains(null!)) throw new JsonException();
        foreach (string key in loaded.Slips.Keys.ToList())
        {
            var slip = loaded.Slips[key] ??= new Slip();
            slip.Hours ??= [];
            foreach (int percent in AppState.Percents) slip.Hours.TryAdd(percent, 0);
        }
        loaded.AgreedRate = Math.Clamp(loaded.AgreedRate, 0, AppState.HighestRate);
        if (loaded.RestEnd is { } end) loaded.RestEnd = Math.Clamp(end, 1440, 3 * 1440 - 1);
        if (loaded.WorkingSince is { } work) loaded.WorkingSince = WallClock(work);
        if (loaded.RestingSince is { } resting) loaded.RestingSince = WallClock(resting);
        loaded.Rests = loaded.Rests.Select(r => new Rest(WallClock(r.From), WallClock(r.To))).ToList();
        loaded.MoveOldPayslip();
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

    public string RateMeaning(int percent) => percent switch
    {
        100 => T("ساعات عادية", "Normal hours"),
        125 => T("أول ساعتين إضافي", "First 2 overtime hours"),
        150 => T("إضافي بعد أول ساعتين، أو شغل بالعطلة", "Overtime after the first 2 hours, or rest-day work"),
        175 => T("أول ساعتين إضافي بالعطلة", "First 2 overtime hours on a rest day"),
        _ => T("إضافي بالعطلة، بعد أول ساعتين", "Rest-day overtime after the first 2 hours"),
    };

    public string LimitReason(ShiftPay s)
    {
        string hours = Clock(s.DailyLimit);
        if (s.DailyLimit != LaborRules.NightDay)
            return T($"الإضافي ببلش بعد {hours} ساعات.", $"Overtime starts after {hours} hours.");
        return s.IsNight
            ? T("وردية ليل: الإضافي ببلش بعد 7 ساعات.", "Night shift: overtime starts after 7 hours.")
            : s.Shift.Start.AddDays(1).DayOfWeek != State.RestDay ? T("في وردية ليل بهاليوم: الإضافي ببلش بعد 7 ساعات.", "There is a night shift this day: overtime starts after 7 hours.")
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
