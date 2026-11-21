namespace LQAUTO.Modules.MayTinh;

public sealed class MayTinhWordDetection
{
    public string Text { get; set; } = string.Empty;

    public int X { get; set; }

    public int Y { get; set; }

    public int Width { get; set; }

    public int Height { get; set; }

    public float Confidence { get; set; }

    public int Bottom => Y + Height;
}
