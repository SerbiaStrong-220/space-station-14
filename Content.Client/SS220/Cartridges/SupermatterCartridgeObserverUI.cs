// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt
using Content.Client.UserInterface.Fragments;
using Robust.Client.UserInterface;
using Content.Shared.SS220.SuperMatter.Ui;

namespace Content.Client.SS220.Cartridges;

public sealed partial class SupermatterObserverUi : UIFragment
{
    public bool IsInitd => _isInitd;
    public bool IsOpen => _fragment is { Disposed: false, IsInsideTree: true };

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
        var fragment = new SupermatterObserverUiFragment { ReceiverOwner = fragmentOwner };
        _fragment = fragment;
        _isInitd = false;

        fragment.OnServerButtonPressed += (args, observerComp) =>
            {
                if (args.Button.Pressed)
                    fragment.Observer = observerComp;
                else
                    fragment.Observer = null;
                fragment.CrystalKey = null;
                fragment.LoadCrystal();
            };
        fragment.OnCrystalButtonPressed += (args, crystalKey) =>
            {
                if (args.Button.Pressed)
                    fragment.CrystalKey = crystalKey;
                else
                    fragment.CrystalKey = null;
                fragment.LoadCachedData();
            };
        fragment.OnRefreshButton += (_) =>
        {
            if (ReferenceEquals(_fragment, fragment))
                _isInitd = false;
        };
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
