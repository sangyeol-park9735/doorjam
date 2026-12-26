namespace Doorjam.Drawing;

public static class Ink
{
    public static readonly SKColor Night = new(0x10, 0x18, 0x20), Floor = new(0x1B, 0x28, 0x33), Line = new(0x2A, 0x3B, 0x49),
        Bone = new(0xF3, 0xEF, 0xE4), Soft = new(0x9D, 0xB0, 0xBC), Teal = new(0x35, 0xC4, 0xB5), Orange = new(0xFF, 0x8A, 0x3D), Red = new(0xEF, 0x4B, 0x4B);

    /// <summary>Bone for someone who walked straight out, orange after 8 lost seconds, red from 20.</summary>
    public static SKColor Lost(float seconds) => seconds < 8 ? Mix(Bone, Orange, seconds / 8) : Mix(Orange, Red, MathF.Min(1, (seconds - 8) / 12));

    public static SKColor Mix(SKColor a, SKColor b, float k) =>
        new((byte)(a.Red + (b.Red - a.Red) * k), (byte)(a.Green + (b.Green - a.Green) * k), (byte)(a.Blue + (b.Blue - a.Blue) * k));
}
