using System.Text.Json;
using Microsoft.JSInterop;
using Payslip.Core;

namespace Payslip.App;

/// <summary>The saved data and its results, shared by all screens.</summary>
public class Store(IJSRuntime js)
{
    const string Key = "payslip-state";

    public AppState State { get; private set; } = new();
    public List<ShiftPay> Result { get; private set; } = [];
    public DateOnly Month { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    public bool DamagedData { get; private set; }

    /// <summary>Raised when something outside the current screen must redraw, such as the language.</summary>
    public event Action? Changed;

    public string T(string arabic, string english) => State.English ? english : arabic;

    public IEnumerable<ShiftPay> ResultFor(DateOnly month) =>
        Result.Where(r => r.Shift.Start.Year == month.Year && r.Shift.Start.Month == month.Month);

    public async Task Load()
    {
        var json = await js.InvokeAsync<string?>("localStorage.getItem", Key);
        if (json is null) return;
        try
        {
            Use(json);
        }
        catch (Exception e) when (e is JsonException or ArgumentException)
        {
            // Keep the unreadable copy, so the next save does not wipe it.
            await js.InvokeVoidAsync("localStorage.setItem", Key + "-damaged", json);
            DamagedData = true;
        }
    }

    public async Task Save()
    {
        Result = State.Calculate();
        await js.InvokeVoidAsync("localStorage.setItem", Key, Export());
        Changed?.Invoke();
    }

    public string Export() => JsonSerializer.Serialize(State);

    /// <summary>Replaces everything with a backup. Throws and changes nothing if the backup is not valid.</summary>
    public Task Restore(string json)
    {
        Use(json);
        return Save();
    }

    public Task Clear()
    {
        State = new AppState { English = State.English };
        return Save();
    }

    void Use(string json)
    {
        var loaded = JsonSerializer.Deserialize<AppState>(json) ?? throw new JsonException();
        if (loaded.Entries is null || loaded.Slips is null) throw new JsonException();
        loaded.MoveOldPayslip();
        var result = loaded.Calculate();
        State = loaded;
        Result = result;
    }

    static readonly string[] ArabicDays = ["الأحد", "الاثنين", "الثلاثاء", "الأربعاء", "الخميس", "الجمعة", "السبت"];
    static readonly string[] ArabicMonths = ["كانون ثاني", "شباط", "آذار", "نيسان", "أيار", "حزيران", "تموز", "آب", "أيلول", "تشرين أول", "تشرين ثاني", "كانون أول"];

    public string DayName(DayOfWeek d) => T(ArabicDays[(int)d], d.ToString());
    public string MonthName(DateOnly m) => T($"{ArabicMonths[m.Month - 1]} {m.Year}", m.ToString("MMMM yyyy"));

    public static string Money(decimal amount) => "₪" + amount.ToString("N2");
    public static string Clock(int minutes) => $"{minutes / 60}:{minutes % 60:00}";

    public string RateMeaning(int percent) => percent switch
    {
        100 => T("ساعات عادية", "Normal hours"),
        125 => T("أول ساعتين إضافي باليوم", "First 2 overtime hours of a day"),
        150 => T("إضافي من الساعة التالتة، أو شغل بالعطلة", "Overtime from the 3rd hour, or rest-day work"),
        175 => T("أول ساعتين إضافي بالعطلة", "First 2 overtime hours on a rest day"),
        _ => T("إضافي بالعطلة من الساعة التالتة", "Rest-day overtime from the 3rd hour"),
    };

    public string LimitReason(ShiftPay s)
    {
        string hours = Clock(s.DailyLimit);
        if (s.DailyLimit != LaborRules.NightDay)
            return T($"الإضافي ببلش بعد {hours} ساعات.", $"Overtime starts after {hours} hours.");
        return s.IsNight
            ? T("وردية ليل: الإضافي ببلش بعد 7 ساعات.", "Night shift: overtime starts after 7 hours.")
            : T("يوم قبل العطلة: الإضافي ببلش بعد 7 ساعات.", "Day before your rest: overtime starts after 7 hours.");
    }

    public string PartReason(PayPart p)
    {
        bool firstTwo = p.Percent is 125 or 175;
        string why = p.Overtime switch
        {
            Overtime.None => T("ساعات عادية", "Normal hours"),
            Overtime.Daily when firstTwo => T("إضافي، أول ساعتين", "Overtime, first 2 hours"),
            Overtime.Daily => T("إضافي، من الساعة التالتة", "Overtime, from the 3rd hour"),
            _ when firstTwo => T("فوق 42 ساعة بالأسبوع، أول ساعتين", "Over 42 hours this week, first 2 hours"),
            _ => T("فوق 42 ساعة بالأسبوع، من الساعة التالتة", "Over 42 hours this week, from the 3rd hour"),
        };
        return p.IsRest ? why + T("، بوقت العطلة", ", in your weekly rest") : why;
    }
}
