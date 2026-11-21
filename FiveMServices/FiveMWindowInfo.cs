using System;

namespace LQAUTO.FiveMServices;

public sealed class FiveMWindowInfo
{
    public nint Handle { get; set; }
    public int ProcessId { get; set; }
    public string ProcessName { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public int ClientX { get; set; }
    public int ClientY { get; set; }
    public int ClientWidth { get; set; }
    public int ClientHeight { get; set; }

    public bool IsValid => Handle != 0 && ClientWidth > 0 && ClientHeight > 0;

    public override string ToString()
    {
        string name = string.IsNullOrWhiteSpace(ProcessName) ? "Unknown" : ProcessName;
        string title = string.IsNullOrWhiteSpace(Title) ? "No title" : Title;
        return $"{name} - {title} [{ClientWidth}x{ClientHeight}]";
    }
}
