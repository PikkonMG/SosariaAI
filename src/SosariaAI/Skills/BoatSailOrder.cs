namespace SosariaAI.Skills;

/// <summary>What a sailor tells its boat on one tick (<see cref="BoatRules.NextSailOrder"/>).</summary>
public enum BoatSailOrder
{
    /// <summary>The boat already sails the wanted way: say nothing.</summary>
    Keep,

    /// <summary>Give the move order for the wanted way.</summary>
    Steer,

    /// <summary>The boat stopped on its own after a move order: land or another ship is in the way.</summary>
    Blocked
}
