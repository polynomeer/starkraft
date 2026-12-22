using Samjae.Core;

namespace Samjae.Game;

public enum FeedbackKind : byte
{
    SelectionChanged = 1,
    Armed,
    ArmCancelled,
    MovePing,
    AttackPing,
    PatrolPing,
    HarvestPing,
    BuildPing,
    RallyPing,
    CommandIssued,
    Rejected,

    /// <summary>An unarmed minimap click asks the camera to go here.</summary>
    CentreCamera,
}

/// <summary>Why input was refused, as a code so the HUD can translate it.</summary>
public enum InputNotice : byte
{
    None = 0,
    SelectUnitsFirst,
    SelectRallyBuilding,
    SelectProducer,
    NothingToCancel,
    InvalidAttackTarget,
    InvalidBuildPlacement,
    PlaceBuildInMainView,
    OutsideMap,
    NotEnoughResources,
    MissingRequirement,
    QueueFull,
    AlreadyResearched,
}

/// <summary>What the screen and sound should show for one input. It is never read by the rules.</summary>
public readonly record struct InputFeedback(
    FeedbackKind Kind,
    InputNotice Notice = InputNotice.None,
    WorldPoint? At = null,
    bool Queued = false,
    bool OnMinimap = false);
