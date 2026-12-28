// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Globalization;
using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.GameObjects;
using Robust.Client.UserInterface;
using Robust.Shared.Utility;

namespace Content.Client.SS220.Vampire.UI.Controls;

/// <summary>
/// Renders the original ten bitmap digits without modifying the supplied atlas.
/// </summary>
public sealed class VampireBookNumber : Control
{
    private const int DigitWidth = 8;
    private const int DigitHeight = 10;
    private const int Columns = 5;
    private static readonly ResPath DigitAtlas = new("/Textures/SS220/Interface/Vampire/Book/digits.rsi");

    private readonly Texture[] _glyphs = new Texture[10];
    private string _display = string.Empty;

    public int? Value { get; private set; }

    public VampireBookNumber()
    {
        var sprites = IoCManager.Resolve<IEntitySystemManager>().GetEntitySystem<SpriteSystem>();
        var atlas = sprites.Frame0(new SpriteSpecifier.Rsi(DigitAtlas, "book-digits"));
        var atlasOffset = Vector2.Zero;

        // RSI frames can themselves be packed into an atlas. Resolve the real texture before slicing the digits.
        while (atlas is AtlasTexture region)
        {
            atlasOffset += new Vector2(region.SubRegion.Left, region.SubRegion.Top);
            atlas = region.SourceTexture;
        }

        for (var digit = 0; digit < _glyphs.Length; digit++)
        {
            // The supplied atlas maps digits 1-5 to the top row and 6-0 to the bottom row.
            var index = (digit + 9) % 10;
            var position = atlasOffset + new Vector2(index % Columns * DigitWidth, index / Columns * DigitHeight);
            _glyphs[digit] = new AtlasTexture(atlas, UIBox2.FromDimensions(position, new Vector2(DigitWidth, DigitHeight)));
        }
    }

    public void SetValue(int value)
    {
        var clamped = Math.Max(0, value);

        if (Value == clamped)
            return;

        Value = clamped;
        _display = clamped.ToString(CultureInfo.InvariantCulture);
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);

        if (_display.Length == 0)
            return;

        var scale = MathF.Min(PixelWidth / (float) (_display.Length * DigitWidth), PixelHeight / (float) DigitHeight);
        if (scale <= 0)
            return;

        var glyphSize = scale * new Vector2(DigitWidth, DigitHeight);
        var start = (PixelSize - new Vector2(_display.Length * glyphSize.X, glyphSize.Y)) / 2;

        for (var i = 0; i < _display.Length; i++)
        {
            var position = start + new Vector2(i * glyphSize.X, 0);
            handle.DrawTextureRect(_glyphs[_display[i] - '0'], UIBox2.FromDimensions(position, glyphSize));
        }
    }
}
