namespace Payslip.Core;

public static class PayslipComparer
{
    /// <summary>Compares owed time with the hours printed on the payslip, rate by rate.</summary>
    public static List<ComparisonLine> Compare(
        IEnumerable<ShiftPay> owed, decimal agreedRate, IReadOnlyDictionary<int, decimal> paidHours, decimal paidRate)
    {
        var owedHours = owed.SelectMany(s => s.MinutesByPercent)
            .GroupBy(p => p.Key)
            .ToDictionary(g => g.Key, g => g.Sum(p => p.Value) / 60m);

        return owedHours.Keys.Union(paidHours.Keys).Order()
            .Select(percent =>
            {
                decimal o = owedHours.GetValueOrDefault(percent), p = paidHours.GetValueOrDefault(percent);
                return new ComparisonLine(percent, o, p, o * agreedRate * percent / 100, p * paidRate * percent / 100);
            })
            .ToList();
    }
}
