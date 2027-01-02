namespace OstrichFarm.Core.Model;

[Flags] public enum ViewerRoles { None = 0, Vip = 1, Moderator = 2, Broadcaster = 4 }

/// <param name="Detail">For raid plates, the name of the raiding channel.</param>
public sealed record OwnedPlate(DateTimeOffset At, string Source, string Detail);

/// <summary>A viewer's nameplates. Which one is shown is decided by NameplateService.Resolve.</summary>
public sealed class PlateCollection
{
    private readonly Dictionary<string, OwnedPlate> _owned = new();
    private string? _chosen; private ViewerRoles _roles; private bool _firstVisit;

    public IReadOnlyDictionary<string, OwnedPlate> Owned => _owned;
    public int Version { get; private set; }
    public int SavedVersion { get; set; }
    /// <summary>The viewer's own choice. Null: decided automatically.</summary>
    public string? Chosen { get => _chosen; set { if (_chosen != value || _lent != null) { _chosen = value; _lent = null; Version++; } } }
    /// <summary>Shown without being owned, until another choice is made. Not saved.</summary>
    public string? Lent { get => _lent; set { if (_lent != value) { _lent = value; Version++; } } } private string? _lent;
    /// <summary>As last seen in the viewer's chat badges.</summary>
    public ViewerRoles Roles { get => _roles; set { if (_roles != value) { _roles = value; Version++; } } }
    /// <summary>True during a viewer's first ever visit. Not saved.</summary>
    public bool FirstVisit { get => _firstVisit; set { if (_firstVisit != value) { _firstVisit = value; Version++; } } }

    public void Grant(string id, OwnedPlate p) { _owned[id] = p; Version++; }
    public void Revoke(string id) { if (_owned.Remove(id)) { if (_chosen == id) _chosen = null; Version++; } }
}
