// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Client.Graphics;
using Robust.Client.UserInterface.Controls;
using Robust.Client.Utility;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Timing;

namespace Content.Client.SS220.Sponsors;

public sealed class GhostThemePreview : TextureRect
{
    private IRsiStateLike? _state;
    private Direction _direction = Direction.South;
    private int _frame;
    private float _remaining;

    public bool CanRotate => _state is { RsiDirections: not RsiDirectionType.Dir1 };

    /// <summary>
    /// Sets the preview sprite and restarts its animation when it changes.
    /// </summary>
    public void SetSprite(IRsiStateLike state)
    {
        if (_state == state)
            return;

        _state = state;
        _frame = 0;
        _remaining = state.IsAnimated ? Math.Max(0.001f, state.GetDelay(0)) : 0;
        RefreshFrame();
    }

    /// <summary>
    /// Rotates the preview according to the number of supported sprite directions.
    /// </summary>
    public void Rotate(bool left)
    {
        if (!CanRotate)
            return;

        _direction = left ? _direction.TurnCw() : _direction.TurnCcw();
        if (_state?.RsiDirections == RsiDirectionType.Dir4)
            _direction = left ? _direction.TurnCw() : _direction.TurnCcw();
        RefreshFrame();
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        if (!VisibleInTree || _state is not { IsAnimated: true } state)
            return;

        _remaining -= args.DeltaSeconds;
        if (_remaining > 0)
            return;

        // Skip at most one full animation loop after a hitch; avoid unbounded UI work.
        for (var i = 0; i < state.AnimationFrameCount && _remaining <= 0; i++)
        {
            _frame = (_frame + 1) % state.AnimationFrameCount;
            _remaining += Math.Max(0.001f, state.GetDelay(_frame));
        }

        if (_remaining <= 0)
            _remaining = Math.Max(0.001f, state.GetDelay(_frame));

        RefreshFrame();
    }

    private void RefreshFrame()
    {
        if (_state is { } state)
            Texture = state.GetFrame(_direction.Convert(state.RsiDirections), _frame);
    }
}
