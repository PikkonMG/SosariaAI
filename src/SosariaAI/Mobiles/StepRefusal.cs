namespace SosariaAI.Mobiles;

/// <summary>
/// Why the motor refused the last step a walk asked for, kept until a step is taken. A walk
/// that stalled for four hours on open ground, with every step from its tile walkable and
/// other walkers passing by, wrote no cause: the stall line names this one.
/// </summary>
public enum StepRefusal
{
    None,
    Deleted,
    OutOfWorld,
    Frozen,
    Paralyzed,
    Casting,
    GuardLine,
    Tired,
    Blocked
}

public static class StepRefusals
{
    /// <summary>
    /// The state that keeps a character from stepping at all, the first that holds, or
    /// <see cref="StepRefusal.None"/>. A spell being cast holds the step only when the step
    /// clock counts.
    /// </summary>
    public static StepRefusal BadStateOf(bool deleted, bool inWorld, bool frozen, bool paralyzed, bool casting, bool ignoreClock) =>
        deleted ? StepRefusal.Deleted :
        !inWorld ? StepRefusal.OutOfWorld :
        frozen ? StepRefusal.Frozen :
        paralyzed ? StepRefusal.Paralyzed :
        !ignoreClock && casting ? StepRefusal.Casting :
        StepRefusal.None;

    /// <summary>The words the stall line uses for a refusal.</summary>
    public static string Describe(StepRefusal refusal) =>
        refusal switch
        {
            StepRefusal.None => "no step refused",
            StepRefusal.Deleted => "deleted",
            StepRefusal.OutOfWorld => "out of the world",
            StepRefusal.Frozen => "frozen",
            StepRefusal.Paralyzed => "paralyzed",
            StepRefusal.Casting => "casting a spell",
            StepRefusal.GuardLine => "held at the guard line",
            StepRefusal.Tired => "too tired to carry its load",
            _ => "the step was blocked"
        };
}
