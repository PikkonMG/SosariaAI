using SosariaAI.Mobiles;
using Xunit;

namespace SosariaAI.Tests;

public class StepRefusalTests
{
    [Fact]
    public void BadStateOf_NamesTheFirstStateThatHoldsTheStep()
    {
        Assert.Equal(StepRefusal.None, StepRefusals.BadStateOf(false, true, false, false, false, ignoreClock: false));
        Assert.Equal(StepRefusal.Deleted, StepRefusals.BadStateOf(true, false, true, true, true, ignoreClock: false));
        Assert.Equal(StepRefusal.OutOfWorld, StepRefusals.BadStateOf(false, false, true, false, false, ignoreClock: false));
        Assert.Equal(StepRefusal.Frozen, StepRefusals.BadStateOf(false, true, true, true, false, ignoreClock: false));
        Assert.Equal(StepRefusal.Paralyzed, StepRefusals.BadStateOf(false, true, false, true, true, ignoreClock: false));
        Assert.Equal(StepRefusal.Casting, StepRefusals.BadStateOf(false, true, false, false, true, ignoreClock: false));
    }

    [Fact]
    public void BadStateOf_ASpellHoldsTheStepOnlyOnTheStepClock()
    {
        Assert.Equal(StepRefusal.None, StepRefusals.BadStateOf(false, true, false, false, true, ignoreClock: true));
    }

    [Fact]
    public void Describe_EveryRefusalHasWords()
    {
        foreach (var refusal in System.Enum.GetValues<StepRefusal>())
        {
            Assert.False(string.IsNullOrWhiteSpace(StepRefusals.Describe(refusal)));
        }

        Assert.Equal("casting a spell", StepRefusals.Describe(StepRefusal.Casting));
        Assert.Equal("no step refused", StepRefusals.Describe(StepRefusal.None));
        Assert.Equal("too tired to carry its load", StepRefusals.Describe(StepRefusal.Tired));
    }
}
