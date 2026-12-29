namespace Payslip.Core;

/// <summary>What the state takes from a monthly salary, 2026 rates. Sources: docs/rules.md.</summary>
public record Deductions(decimal IncomeTax, decimal NationalInsurance, decimal Health);

public static class TaxRules
{
    public const int Year = 2026;
    public const decimal CreditPoint = 242;

    /// <summary>The law keeps brackets and credit points unchanged until the end of 2027. Insurance and pension limits still move every January.</summary>
    public static bool KnowsIncomeTax(int year) => year is Year or 2027;

    static readonly (decimal UpTo, decimal Rate)[] Brackets =
        [(7_010, .10m), (10_060, .14m), (19_000, .20m), (25_100, .31m), (46_690, .35m), (60_130, .47m), (decimal.MaxValue, .50m)];

    // The compulsory worker's share. It is taken from normal pay up to the average wage, not from overtime.
    const decimal PensionShare = .06m, PensionCeiling = 13_769;

    public static decimal Pension(decimal normalPay) => Math.Min(normalPay, PensionCeiling) * PensionShare;

    const decimal ReducedUpTo = 7_703, InsuranceCeiling = 51_910;
    const decimal PensionCreditRate = .35m, PensionCreditShare = .07m, PensionCreditSalary = 9_700;

    /// <param name="pension">The worker's own pension payment, which lowers income tax.</param>
    public static Deductions Expected(decimal gross, decimal creditPoints, decimal pension)
    {
        decimal tax = 0, from = 0;
        foreach (var (upTo, rate) in Brackets)
        {
            tax += Math.Max(0, Math.Min(gross, upTo) - from) * rate;
            from = upTo;
        }
        decimal pensionCredit = Math.Min(pension, Math.Min(gross, PensionCreditSalary) * PensionCreditShare) * PensionCreditRate;
        tax = Math.Max(0, tax - creditPoints * CreditPoint - pensionCredit);

        decimal low = Math.Min(gross, ReducedUpTo), high = Math.Max(0, Math.Min(gross, InsuranceCeiling) - ReducedUpTo);
        return new Deductions(Math.Round(tax, 2), Math.Round(low * .0104m + high * .07m, 2), Math.Round(low * .0323m + high * .0517m, 2));
    }
}
