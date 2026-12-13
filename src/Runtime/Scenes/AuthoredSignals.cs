using Godot;
using NetDot2D.Pack;

namespace NetDot2D.Runtime;

// Implemented explicitly by the generated partial receiver in the game assembly.
public interface IAuthoredSignalTarget
{
    Delegate? GetHandler(SceneSignal signal, string method);
}

internal sealed partial class SceneBinder
{
    private static void BindAuthoredSignals(NodeRecord[] records, List<Node> nodes)
    {
        for (int i=0;i<records.Length;i++)
            if (records[i].Connections is {} connections)
                foreach (var connection in connections)
                {
                    if ((uint)connection.Target >= (uint)nodes.Count)
                        throw new InvalidDataException($"{records[i].Name}: invalid authored signal target index {connection.Target}");
                    BindAuthoredSignal(nodes[i],nodes[connection.Target],connection);
                }
    }

    private static void BindAuthoredSignal(Node source, Node target, SceneConnection connection)
    {
        var handler = (target as IAuthoredSignalTarget)?.GetHandler(connection.Signal,connection.Method);
        switch (connection.Signal,source,handler)
        {
            case (SceneSignal.Pressed,BaseButton button,Action pressed):
                void Pressed() { if (!source.IsFreed && !target.IsFreed) pressed(); }
                button.Pressed += Pressed;
                OnReleased(() => button.Pressed -= Pressed);
                break;
            case (SceneSignal.Toggled,BaseButton button,Action<bool> toggled):
                void Toggled(bool value) { if (!source.IsFreed && !target.IsFreed) toggled(value); }
                button.Toggled += Toggled;
                OnReleased(() => button.Toggled -= Toggled);
                break;
            case (SceneSignal.ValueChanged,Godot.Range range,Action<double> changed):
                void Changed(double value) { if (!source.IsFreed && !target.IsFreed) changed(value); }
                range.ValueChanged += Changed;
                OnReleased(() => range.ValueChanged -= Changed);
                break;
            case (SceneSignal.Timeout,Godot.Timer timer,Action timeout):
                void Timeout() { if (!source.IsFreed && !target.IsFreed) timeout(); }
                timer.Timeout += Timeout;
                OnReleased(() => timer.Timeout -= Timeout);
                break;
            default:
                throw new InvalidDataException($"{source.Name}: cannot bind authored {connection.Signal} to {target.Name}.{connection.Method}");
        }

        void OnReleased(Action detach)
        {
            source.Released += Disconnect;
            if (source != target) target.Released += Disconnect;
            void Disconnect()
            {
                detach();
                source.Released -= Disconnect;
                if (source != target) target.Released -= Disconnect;
            }
        }
    }
}
