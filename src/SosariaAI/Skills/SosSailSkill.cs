using Server;
using Server.Items;
using Server.Multis;
using SosariaAI.Behaviour;
using SosariaAI.Configuration;
using SosariaAI.Mobiles;

namespace SosariaAI.Skills;

/// <summary>
/// Sails an owned boat to the SOS target. A fisher who caught a bottle walks back to its boat,
/// boards it, raises the anchor and steers toward the wreck. Within reach of the target the boat
/// stops and the anchor drops, so the next fish step can raise the chest.
/// </summary>
public sealed class SosSailSkill : Skill
{
    /// <summary>The engine lets a fisher pull the chest only within this range of the SOS target.</summary>
    public const int ChestRange = 60;

    private const string NoSosWhy = "no SOS in the pack";
    private const string NoBoatWhy = "no owned boat";
    private const string WrongMapWhy = "the SOS names another map";
    private const string WalkFailedWhy = "the walk to the boat failed";
    private const string BoatGoneWhy = "the boat is gone";
    private const string SosGoneWhy = "the SOS is gone";
    private const string BlockedWhy = "the boat is blocked on the way to the SOS";

    private SosariaCharacter _character;
    private SOS _sos;
    private BaseBoat _boat;
    private TravelSkill _walk;
    private bool _aboard;
    private bool _ordered;

    public override string Name => SkillKinds.SosSail;

    public override bool Begin(SosariaCharacter character)
    {
        _character = character;
        _sos = FindSos(character);
        _boat = BoatRules.OwnedBoat(character.BoatSerial);
        _walk = null;
        _aboard = false;
        _ordered = false;

        if (_sos == null)
        {
            return CannotStart(NoSosWhy);
        }

        if (_boat == null)
        {
            return CannotStart(NoBoatWhy);
        }

        if (character.Map != _sos.TargetMap)
        {
            return CannotStart(WrongMapWhy);
        }

        if (_boat.Contains(character))
        {
            _aboard = true;
        }
        else
        {
            var plank = BoatRules.NearerPlank(_boat, character.Location);

            if (plank == null)
            {
                return CannotStart(BoatRules.NoPlankWhy);
            }

            _walk = new TravelSkill(plank.Location, BoatRules.PlankUseRange);

            if (!_walk.Begin(character))
            {
                return CannotStart(TravelSkill.WithWalkWhy(WalkFailedWhy, _walk));
            }
        }

        return true;
    }

    public override SkillStatus Tick()
    {
        if (_character == null || _sos is not { Deleted: false } || !IsChildOfPack(_sos, _character))
        {
            return Fail(SosGoneWhy);
        }

        _boat = _boat != null && !_boat.Deleted ? _boat : BoatRules.OwnedBoat(_character.BoatSerial);

        if (_boat == null)
        {
            return Fail(BoatGoneWhy);
        }

        if (_character.Map != _sos.TargetMap)
        {
            return Fail(WrongMapWhy);
        }

        if (!_aboard)
        {
            var walk = _walk?.Tick() ?? SkillStatus.Failed;

            if (walk == SkillStatus.Running)
            {
                return SkillStatus.Running;
            }

            if (walk != SkillStatus.Done)
            {
                return Fail(TravelSkill.WithWalkWhy(WalkFailedWhy, _walk));
            }

            var why = BoatRules.Board(_character, _boat);

            if (why != null)
            {
                return Fail(why);
            }

            _aboard = true;
        }

        if (_character.InRange(_sos.TargetLocation, ChestRange))
        {
            _boat.StopMove(false);
            _boat.LowerAnchor(false);
            return SkillStatus.Done;
        }

        var relative = BoatRules.RelativeDirection(_boat, _sos.TargetLocation);

        switch (BoatRules.NextSailOrder(_ordered, _boat.IsMoving, _boat.Moving, relative))
        {
            case BoatSailOrder.Blocked:
                _boat.LowerAnchor(false);
                return Fail(BlockedWhy);
            case BoatSailOrder.Steer:
                _boat.RaiseAnchor(false);
                _ordered = _boat.StartMove(relative, fast: false);
                break;
        }

        return SkillStatus.Running;
    }

    public override void Abort()
    {
        _walk?.Abort();
        _walk = null;
        _boat?.StopMove(false);
        _character = null;
        _sos = null;
        _boat = null;
    }

    private static SOS FindSos(SosariaCharacter character) =>
        character?.Backpack?.FindItemByType<SOS>();

    private static bool IsChildOfPack(SOS sos, SosariaCharacter character) =>
        sos.IsChildOf(character?.Backpack);
}
