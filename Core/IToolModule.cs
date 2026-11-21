using Avalonia.Controls;

namespace LQAUTO.Core;

public interface IToolModule
{
    string Name { get; }

    bool IsRunning { get; }

    Control CreateView();

    bool Start();

    void Stop();
}
