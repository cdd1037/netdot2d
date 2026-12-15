using Godot;

internal static partial class UnitChecks
{
    private static void SpinBoxNumbers()
    {
        var spin = new SpinBox { MinValue = -100, Step = .25, Value = 3.25, Format = "%s px" };
        var entry = spin.GetLineEdit();
        Check(entry.Text == "3.3 px", "positive half step rounds away from zero");
        spin.Value = -3.25;
        Check(entry.Text == "-3.3 px", "negative half step rounds away from zero");
        spin.Format = "%.1f";
        Check(entry.Text == "-3.3", "explicit precision uses the same rounding");
        spin.Step = .125;
        spin.Value = 1.125;
        spin.Format = "%.2f";
        Check(entry.Text == "1.13", "two-place midpoint");
        spin.Step = 0;
        spin.Value = 2.675;
        Check(entry.Text == "2.67", "an inexact double below the midpoint must not round up");
        spin.Format = "%s";
        spin.Value = 1;
        Check(entry.Text == "1.0", "fractional steps retain one decimal");
        spin.Step = 1;
        Check(entry.Text == "1", "changing step refreshes displayed precision");
        spin.Free();
        Console.WriteLine("PASS SpinBox signed midpoint rounding, explicit precision and integral values");
    }
}
