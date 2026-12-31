using System.Numerics;
using Dustline.Game.Audio;
using Dustline.Game.Characters.Soldiers;
using Dustline.Game.Combat;

namespace Dustline.Game.AI;

/// <summary>Tracks the guard's voice and animation contacts independently of tactical decisions.</summary>
internal sealed class GuardSounds
{
    private string? _line;
    private float _delay;
    private GuardAlert _alert;
    private float _health = Soldier.FullHealth;

    internal void Reset()
    {
        _line = null;
        _alert = GuardAlert.Calm;
        _health = Soldier.FullHealth;
    }

    internal void Queue(string line, float delay)
    {
        _line = line;
        _delay = delay;
    }

    internal void IfQuiet(string line, float delay)
    {
        if (_line is null)
        {
            Queue(line, delay);
        }
    }

    internal void Update(Guard guard, GuardSquad squad, ShotTargets targets, float now, float dt)
    {
        Soldier body = guard.Body;
        SoundCues sounds = squad.Sounds;
        if (body.Health < _health)
        {
            _line = null;
            if (body.IsAlive || _health < Soldier.FullHealth)
            {
                Queue(body.IsAlive ? "say_hurt0" : "say_death0", 0f);
            }

            if (!body.IsAlive)
            {
                NotifyNearest(squad, body.Feet);
            }

            _health = body.Health;
        }

        if (_line is not null && (_delay -= dt) <= 0f)
        {
            Vector3 at = body.Feet + (Vector3.UnitY * 1.6f);
            if (Vector3.Distance(at, squad.PlayerEye) < 50f)
            {
                sounds.Say(_line, at, guard.Number, now);
            }

            _line = null;
        }

        if (body.IsAlive && guard.Alert != _alert)
        {
            if (guard.Alert == GuardAlert.Fight)
            {
                IfQuiet("say_contact0", 0.25f);
            }
            else if (_alert == GuardAlert.Fight)
            {
                IfQuiet("say_lost0", 0.25f);
            }
            else if (guard.Alert == GuardAlert.Search)
            {
                IfQuiet("say_what0", 0.25f);
            }

            _alert = guard.Alert;
        }

        if (!body.Rig.Stepped)
        {
            return;
        }

        if (!body.IsAlive)
        {
            sounds.PlayAt(sounds.Take(Takes.Fall), body.Feet, 0.8f, 7f);
        }
        else if (Vector3.Distance(body.Feet, squad.PlayerEye) < 25f)
        {
            float volume = guard.Alert == GuardAlert.Fight ? 0.13f * body.Velocity.Length() : 0.2f;
            sounds.PlayAt(sounds.Take(targets.UnderRoof(body.Eye) ? Takes.Step : Takes.StepSand), body.Feet, volume, 5f);
        }
    }

    private static void NotifyNearest(GuardSquad squad, Vector3 at)
    {
        Guard? nearest = null;
        float range = 20f;
        foreach (Guard other in squad.Guards)
        {
            float distance = Vector3.Distance(other.Body.Feet, at);
            if (other.Body.IsAlive && other.Alert == GuardAlert.Fight && distance < range)
            {
                nearest = other;
                range = distance;
            }
        }

        nearest?.Audio.Queue("say_down0", 1.1f);
    }
}
