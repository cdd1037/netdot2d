namespace Godot;

public readonly record struct Callable(Action Handler)
{
    public static Callable From(Action a) => new(a);
    internal Func<Variant>? Function { get; init; }
    public static Callable From(Func<Variant> value) => new(() => { _ = value(); }) { Function = value };
    internal Action<Variant>? OneArgument { get; init; }
    public static Callable From<T>(Action<T> action)
    {
        ArgumentNullException.ThrowIfNull(action);
        return new(() => throw new ArgumentException("this Callable requires one argument"))
        {
            OneArgument = value => action(ConvertOneArgument<T>(value))
        };
    }
    internal Action<Variant, Variant>? TwoArguments { get; init; }
    public static Callable From<T1, T2>(Action<T1, T2> action)
    {
        ArgumentNullException.ThrowIfNull(action);
        return new(() => throw new ArgumentException("this Callable requires two arguments"))
        {
            TwoArguments = (first, second) => action(ConvertOneArgument<T1>(first), ConvertOneArgument<T2>(second))
        };
    }
    public Variant Call(Variant first, Variant second)
    {
        (TwoArguments ?? throw new ArgumentException("this Callable does not take two arguments"))(first, second);
        return default;
    }
    private static T ConvertOneArgument<T>(Variant value)
    {
        if (typeof(T) == typeof(Variant)) return (T)(object)value;
        if (value.VariantType is Variant.Type.Int or Variant.Type.Float)
        {
            if (typeof(T) == typeof(float)) return (T)(object)(float)value.AsDouble();
            if (typeof(T) == typeof(double)) return (T)(object)value.AsDouble();
            if (typeof(T) == typeof(long)) return (T)(object)value.AsInt64();
            if (typeof(T) == typeof(int)) return (T)(object)checked((int)value.AsInt64());
        }
        if (value.TryGetExact<T>(out var typed)) return typed;
        if (value.VariantType == Variant.Type.Nil && default(T) is null) return default!;
        throw new ArgumentException($"Callable argument cannot be converted to {typeof(T).Name}");
    }
    public Variant Call(Variant argument)
    {
        (OneArgument ?? throw new ArgumentException("this Callable does not take one argument"))(argument);
        return default;
    }
    public Variant Call()
    {
        if (Function is { } get) return get();
        Handler?.Invoke(); return default;
    }
    private static SceneTree DeferredTree() => SceneTree.Active ?? throw new InvalidOperationException("no active tree");
    public void CallDeferred()
    {
        var callable = this;
        DeferredTree().Defer(() => callable.Call());
    }
    public void CallDeferred(Variant argument)
    {
        var callable = this;
        DeferredTree().Defer(() => callable.Call(argument));
    }
    public void CallDeferred(Variant first, Variant second)
    {
        var callable = this;
        DeferredTree().Defer(() => callable.Call(first, second));
    }
}
