namespace Godot;

public class Range : Control
{
    private double _min, _max = 100, _step = 1, _page, _value;
    public event Action? Changed;
    private void NotifyRangeChanged() { if (!_blockSignals) Changed?.Invoke(); }
    public double MinValue { get => _min; set { if (!double.IsFinite(value) || _min == value) return; QueueRedraw(); _min = value; if (_max < _min) _max = _min; Value = _value; NotifyRangeChanged(); } }
    public double MaxValue { get => _max; set { if (!double.IsFinite(value) || _max == value) return; QueueRedraw(); _max = value; if (_min > _max) _min = _max; Value = _value; NotifyRangeChanged(); } }
    public double Step { get => _step; set { if (double.IsFinite(value) && value >= 0 && _step != value) { _step = value; NotifyRangeChanged(); } } }
    public double Page { get => _page; set { if (double.IsFinite(value) && _page != Math.Max(0, value)) { _page = Math.Max(0, value); Value = _value; NotifyRangeChanged(); } } }
    public bool Rounded { get; set; }
    public bool AllowGreater { get; set; }
    public bool AllowLesser { get; set; }
    public double Value { get => _value; set => Store(value, true); }
    public double Ratio
    {
        get => _max > _min ? Math.Clamp((_value - _min) / (_max - _min), 0, 1) : 1;
        set => Value = _min + Math.Clamp(value, 0, 1) * (_max - _min);
    }
    private double Upper => Math.Max(_min, _max - _page);
    public event Action<double>? ValueChanged;
    private bool _blockSignals;
    public bool IsBlockingSignals() => _blockSignals;
    public void SetBlockSignals(bool enable) => _blockSignals = enable;
    protected virtual void OnValueStored() { }
    protected void NotifyValueChanged() { if (!_blockSignals) ValueChanged?.Invoke(Value); }
    public void SetValueNoSignal(double value) => Store(value, false);
    private void Store(double value, bool signal)
    {
        if (!double.IsFinite(value)) return;
        if (_step > 0) value = Math.Floor((value - _min) / _step + .5) * _step + _min;
        if (Rounded) value = Math.Round(value, MidpointRounding.AwayFromZero);
        if (!AllowGreater) value = Math.Min(value, Upper);
        if (!AllowLesser) value = Math.Max(value, _min);
        if (Math.Abs(value - _value) <= 1e-9) return;
        _value = value; OnValueStored(); if (signal) NotifyValueChanged();
    }
}
