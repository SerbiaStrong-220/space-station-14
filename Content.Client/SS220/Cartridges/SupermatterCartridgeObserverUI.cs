// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt
using Content.Client.UserInterface.Fragments;
using Robust.Client.UserInterface;
using Content.Shared.SS220.SuperMatter.Ui;

namespace Content.Client.SS220.Cartridges;

public sealed partial class SupermatterObserverUi : UIFragment
{
    public bool IsInitd => _isInitd;
    public bool IsOpen => _fragment is { Disposed: false, Parent: not null };

    private SupermatterObserverUiFragment? _fragment;
    private WeakReference<BoundUserInterface>? _boundUi;
    private EntityUid? _fragmentOwner;
    private bool _isInitd = true;

    public override Control GetUIFragmentRoot()
    {
        return _fragment!;
    }
    public override void Setup(BoundUserInterface userInterface, EntityUid? fragmentOwner)
    {
        // CartridgeLoader calls Setup again when its state is refreshed, even if the same root
        // is still attached to its window. Do not replace that root with an invisible fragment.
        if (_fragment is { Disposed: false } && _fragmentOwner == fragmentOwner &&
            _boundUi != null && _boundUi.TryGetTarget(out var boundUi) && ReferenceEquals(boundUi, userInterface))
        {
            return;
        }

        _boundUi = new WeakReference<BoundUserInterface>(userInterface);
        _fragmentOwner = fragmentOwner;
        _fragment = new SupermatterObserverUiFragment();
        _isInitd = false;

        _fragment.OnServerButtonPressed += (args, observerComp) =>
            {
                if (args.Button.Pressed)
                    _fragment.Observer = observerComp;
                else
                    _fragment.Observer = null;
                _fragment.CrystalKey = null;
                _fragment.LoadCrystal();
            };
        _fragment.OnCrystalButtonPressed += (args, crystalKey) =>
            {
                if (args.Button.Pressed)
                    _fragment.CrystalKey = crystalKey;
                else
                    _fragment.CrystalKey = null;
                _fragment.LoadCachedData();
            };
        _fragment.OnRefreshButton += (_) =>
            _isInitd = false;
    }
    public override void UpdateState(BoundUserInterfaceState state)
    {
        switch (state)
        {
            case SuperMatterObserverInitState msg:
                _fragment?.LoadState(msg.ObserverEntity);
                _isInitd = true;
                break;
            case SuperMatterObserverUpdateState msg:
                _fragment?.UpdateState(msg);
                break;
        }
    }
}
