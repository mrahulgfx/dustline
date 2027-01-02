using System.Numerics;
using Dustline.Engine.Audio;
using Dustline.Engine.Audio.XAudio2;
using Dustline.Engine.Input;
using Dustline.Engine.Rendering.Cameras;
using Dustline.Engine.Scene;
using Dustline.Game.Audio;
using Dustline.Game.Combat;
using Dustline.Game.Configuration;
using Dustline.Game.World;
using static Dustline.Tests.TestRunner;

namespace Dustline.Tests.Engine;

internal static class AudioTests
{
    private const float Step = 1f / 60f;
    private static readonly FirstPersonCamera Ear = new(Vector2.Zero, 1.6f, 0f);

    public static void Register(TestRunner runner)
    {
        runner.Run("Audio: reach, stereo direction, volumes and indoor wind", Levels);
        runner.Run("Audio: radio order, ducking, release and restart", Radio);
        runner.Run("Audio: one report per shot across empty and multi-step draws", Shots);
        runner.Run("Audio: GOSHAWK distance, rooms, fallbacks and player priority", Reports);
        runner.Run("Audio: shots outside echo, those in rooms, quiet ones and everything else do not", Echoes);
        runner.Run("Audio: wound, fatal hit and fall", GuardHits);
        runner.Run("Audio: dry and tactical reload contacts", Reload);
        runner.Run("Audio: no device logs once and drains silently", Silent);
        runner.Run("Audio: pooled playback allocates nothing", Allocations);
        runner.Run("Audio: without a tune of the game the title's fades in, plays on while the game is held, follows its settings and fades out", Music);
        runner.Run("Audio: music, effects and voices each have a slider that leaves the others alone", Sliders);
        runner.Run("Audio: the tune plays in the menus, and stops once the game starts", Score);
        runner.Run("Audio: approved clips exist and decode without a device", Files);
    }

    private sealed class Output : IAudioOutput
    {
        internal readonly string?[] Names = new string?[AudioMixer.Slots];
        internal readonly Vector2[] Gains = new Vector2[AudioMixer.Slots];
        internal readonly float[] Echoes = new float[AudioMixer.Slots];
        internal int Shots;

        public bool Playing(int slot) => Names[slot] is not null;
        public void Stop(int slot) => Names[slot] = null;
        public void Dispose() => Array.Clear(Names);
        public void Hold(int slot, bool isHeld) => IsHeld[slot] = isHeld;
        internal readonly bool[] IsHeld = new bool[AudioMixer.Slots];
        public void SetGain(int slot, float left, float right) => Gains[slot] = new(left, right);

        public void Start(int slot, string name, float speed, float left, float right, bool loop, float echo = 0f)
        {
            Echoes[slot] = echo;
            if (Playing(slot)) throw new InvalidOperationException("Occupied voice.");
            Names[slot] = name;
            SetGain(slot, left, right);
            if (Array.IndexOf(Takes.Rifle, name) >= 0) Shots++;
        }

        internal int Find(string name) => Array.IndexOf(Names, name);
        internal float Level(string name) => Gains[Find(name)].X;
    }

    private static OutpostSession Session()
    {
        var level = new LevelData("Audio", [])
        {
            Environment = LevelEnvironment.Load(Path.Combine(OutpostAssets.Root, "Maps", "Outpost07", "environment.json"))
        };
        return new OutpostSession(level, combat: PlayerCombat.Load(OutpostAssets.Root, "m4a1", [], new ShotTargets([])));
    }

    private static void Levels()
    {
        AssertNear(AudioMixer.Heard(0, 15), 1, 1e-6f, "At source");
        AssertNear(AudioMixer.Heard(45, 15), 0.25f, 1e-6f, "Three reaches");
        var session = Session();
        var output = new Output();
        using var audio = new GameAudio(session, new AudioConfig(), () => output);
        session.Combat!.Sounds.PlayAt("rifle_far0", Ear.WorldPosition + (Vector3.UnitX * 15), 0.75f, 15);
        audio.Drain(Ear, Step);
        Vector2 shot = output.Gains[output.Find("rifle_far0")];
        AssertNear(shot.X, 0f, 1e-6f, "Left");
        AssertNear(shot.Y, 0.75f * 0.7f * 0.8f * 0.85f * 0.5f, 1e-6f, "Right at reach");
        AssertNear(output.Level("wind"), 0.25f * 0.8f * 0.85f, 1e-6f, "Outside");
        audio.Drain(new FirstPersonCamera(new(-13, 5), 1.6f, 0), 1.25f);
        AssertNear(output.Level("wind"), 0.25f * 0.8f * 0.85f * 0.25f, 1e-6f, "Inside");
    }

    private static void Radio()
    {
        var session = Session();
        var sounds = session.Combat!.Sounds;
        var output = new Output();
        using var audio = new GameAudio(session, new AudioConfig(), () => output);
        sounds.Play("slide");
        sounds.Speak("talk1_0_0");
        sounds.Speak("talk1_7_0");
        audio.Drain(Ear, 0.1f);
        audio.Drain(Ear, 0.1f);
        AssertNear(output.Level("talk1_0_0"), 1.05f * 0.8f, 1e-6f, "Voice");
        AssertTrue(output.Find("talk1_7_0") < 0, "Lines overlapped.");
        float gain = 0.7f * 0.8f * 0.85f;
        AssertNear(output.Level("slide"), gain * 0.3f, 1e-6f, "Ducked");
        output.Stop(output.Find("talk1_0_0"));
        audio.Drain(Ear, Step);
        output.Stop(output.Find("talk1_7_0"));
        for (int i = 0; i < 8; i++) audio.Drain(Ear, 0.1f);
        AssertNear(output.Level("slide"), gain, 1e-6f, "Released");
        sounds.Speak("talk1_0_0");
        sounds.Speak("talk1_7_0");
        audio.Drain(Ear, Step);
        sounds.Play("empty");
        session.Restart();
        audio.Drain(Ear, Step);
        AssertTrue(output.Names.All(n => n is null or "wind"), "Old cues survived restart.");

        // A menu holds everything, and what was started over behind it begins in silence.
        sounds.Speak("talk1_0_0");
        audio.Draw(Ear);
        audio.Pause(true);
        sounds.Play("empty");
        audio.Draw(Ear);
        AssertTrue(output.IsHeld[output.Find("wind")] && output.Find("empty") < 0, "Nothing new may sound behind a menu.");
        session.Restart();
        audio.Pause(false);
        AssertTrue(!output.IsHeld.Contains(true) && output.Names.All(n => n is null), "The old fight must not be heard after a restart.");
    }

    private static void Music()
    {
        var session = Session();
        var output = new Output();
        var settings = new PlayerSettings { Music = 20f };
        using var audio = new GameAudio(session, new AudioConfig(), () => output, settings) { HasScore = false };
        void Frames(bool hasMusic)
        {
            for (int i = 0; i < 60; i++)
            {
                Thread.Sleep(2);
                audio.Draw(Ear, hasMusic);
            }
        }

        audio.Pause(true);
        Frames(true);
        float early = output.Level("music_menu");
        Frames(true);
        AssertTrue(early > 0f && output.Level("music_menu") > early && output.Level("music_menu") <= 0.2f, "The tune fades in up to its setting.");
        AssertTrue(!output.IsHeld[output.Find("music_menu")] && output.Find("wind") < 0, "Only the tune plays in the title.");
        audio.Pause(false);
        Frames(false);
        Frames(false);
        Frames(false);
        AssertTrue(output.Find("music_menu") < 0 && output.Find("wind") >= 0, "In the game there is only the place.");
    }

    private static void Sliders()
    {
        foreach (string silent in new[] { "music_menu", "mag_in", "talk1_0_0" })
        {
            var session = Session();
            var output = new Output();
            var settings = new PlayerSettings
            {
                Music = silent == "music_menu" ? 0f : 100f, Effects = silent == "mag_in" ? 0f : 100f, Voices = silent == "talk1_0_0" ? 0f : 100f
            };
            using var audio = new GameAudio(session, new AudioConfig(), () => output, settings) { HasScore = false };
            session.Combat!.Sounds.Play("mag_in");
            session.Combat.Sounds.Speak("talk1_0_0");
            for (int i = 0; i < 20; i++)
            {
                Thread.Sleep(2);
                audio.Draw(Ear, hasMusic: true);
            }

            foreach (string name in new[] { "music_menu", "mag_in", "talk1_0_0" })
            {
                AssertTrue(output.Find(name) >= 0 && (output.Level(name) > 0f) == (name != silent), $"With {silent} at zero, {name} plays at {(output.Find(name) < 0 ? -1f : output.Level(name))}.");
            }
        }
    }

    private static void Score()
    {
        var session = Session();
        var output = new Output();
        var settings = new PlayerSettings { Music = 100f };
        using var audio = new GameAudio(session, new AudioConfig(), () => output, settings) { HasScore = true };
        void Frames(bool hasMusic, Func<bool> isDone)
        {
            for (int i = 0; i < 2000 && !isDone(); i++)
            {
                Thread.Sleep(2);
                audio.Draw(Ear, hasMusic);
            }
        }

        audio.Pause(true);
        Frames(hasMusic: true, () => output.Find("music_game") >= 0 && output.Level("music_game") > 0.99f);
        AssertTrue(output.Find("music_game") >= 0 && output.Level("music_game") > 0.99f, "The menus have the tune at the full setting.");
        audio.Draw(Ear, hasMusic: true, menuSound: "menu_move");
        audio.Draw(Ear, hasMusic: true, menuSound: "menu_choose");
        AssertTrue(output.Find("menu_move") < 0 && output.Find("menu_choose") >= 0 && !output.IsHeld[output.Find("menu_choose")], "Clicks are heard over it, the last one at once.");
        audio.Pause(false);
        Frames(hasMusic: false, () => output.Find("music_game") < 0);
        AssertTrue(output.Find("music_game") < 0, "Once the game starts no tune plays.");
    }

    private static void Shots()
    {
        var session = Session();
        var output = new Output();
        using var audio = new GameAudio(session, new AudioConfig(), () => output);
        for (int i = 0; i < 30; i++) session.StepSimulation(MovementInputState.Zero with { Fire = true }, Step);
        var gun = session.Combat!.Weapon;
        int shots = gun.Definition.MagazineCapacity - gun.Magazine;
        audio.Draw(Ear);
        AssertTrue(shots > 1 && output.Shots == shots, "Lost a shot.");
        audio.Draw(Ear);
        AssertTrue(output.Shots == shots, "Repeated a shot.");
        var squad = session.Squad!;
        squad.Fire(squad.PlayerEye + new Vector3(0, 0, 10), squad.PlayerEye, false);
        audio.Draw(Ear);
        AssertTrue(output.Find("whiz") >= 0 && output.Find("goshawk_close") >= 0, "Missing guard report or miss.");
    }

    private static void Reports()
    {
        var session = Session();
        using var audio = new GameAudio(session, new AudioConfig(), () => new Output());
        var sounds = session.Combat!.Sounds;
        Vector3 room = new(-13, 1.6f, 5);
        sounds.GuardShot(Ear.WorldPosition, 15f);
        sounds.GuardShot(Ear.WorldPosition, 15.1f);
        sounds.GuardShot(room, 5f);
        sounds.PlayerShot(room, Takes.Rifle, isQuiet: false, volume: 0.55f);
        sounds.HasGoshawkReports = false;
        sounds.GuardShot(room, 5f);
        sounds.PlayerShot(room, Takes.Rifle, isQuiet: false, volume: 0.55f);
        sounds.HasIndoorRifle = false;
        sounds.PlayerShot(room, Takes.Rifle, isQuiet: false, volume: 0.55f);
        var cues = sounds.Pending;
        AssertTrue(cues.Count == 7 && cues[0].Name == "goshawk_close" && cues[1].Name == "goshawk_distant"
            && cues[2].Name == "goshawk_indoor" && cues[3].Name == "flow_indoor"
            && Takes.GoshawkFar.Contains(cues[4].Name) && cues[5].Name == "flow_indoor"
            && Takes.Rifle.Contains(cues[6].Name), "Wrong rifle report.");
        AssertNear(cues[0].Volume, 0.39f, 1e-6f, "Close guard level");
        AssertNear(cues[1].Volume, 0.45f, 1e-6f, "Distant guard level");
        AssertNear(cues[4].Volume, 0.33f, 1e-6f, "Fallback guard level");
        AssertNear(cues[0].Reach, 26f, 1e-6f, "Guard half-volume distance");
        AssertTrue(cues.Where(cue => cue.Reach > 0f).All(cue => cue.Speed is >= 1f and <= 1.04f),
            "Guard shots must play at natural speed or slightly faster.");
        AssertTrue(cues[1].Volume > cues[0].Volume && cues[1].Volume < cues[3].Volume,
            "Distant guards need compensation while the player stays louder.");
    }

    private static void Echoes()
    {
        var session = Session();
        Vector3 outside = Ear.WorldPosition, room = new(-13, 1.6f, 5);
        float EchoOf(Action<SoundCues> play)
        {
            var output = new Output();
            using var audio = new GameAudio(session, new AudioConfig(), () => output);
            play(session.Combat!.Sounds);
            audio.Drain(Ear, Step);
            return Enumerable.Range(0, AudioMixer.Slots).Where(slot => output.Names[slot] is not (null or "wind")).Max(slot => output.Echoes[slot]);
        }

        AssertTrue(EchoOf(sounds => sounds.PlayerShot(outside, Takes.Rifle, false, 0.55f)) == 1f, "A rifle has to echo outside.");
        AssertTrue(EchoOf(sounds => sounds.PlayerShot(outside, ["magnum0"], false, 0.55f)) == 1f, "A pistol has to echo outside.");
        AssertTrue(EchoOf(sounds => sounds.GuardShot(outside, 5f)) == 1f, "A guard's shot has to echo outside.");
        AssertTrue(EchoOf(sounds => sounds.PlayerShot(room, Takes.Rifle, false, 0.55f)) == 0f, "The recording for rooms has its own echo.");
        AssertTrue(EchoOf(sounds => sounds.GuardShot(room, 5f)) == 0f, "A guard's shot in a room has its own echo.");
        AssertTrue(EchoOf(sounds => sounds.PlayerShot(outside, ["smg_sd0"], true, 1f)) == 0f, "A quiet gun does not echo.");
        AssertTrue(EchoOf(sounds => sounds.Play("mag_in", 0.6f)) == 0f, "Only shots echo.");
    }

    private static void GuardHits()
    {
        var guard = OutpostCharacters.Load(OutpostAssets.Root).Soldiers.First(s => s.IsHostile);
        var combat = PlayerCombat.Load(OutpostAssets.Root, "m4a1", [], new ShotTargets([guard]));
        var session = new OutpostSession(new LevelData("Audio", []), spawnPosition: new Vector2(0, 10), soldiers: [guard], combat: combat);
        var cues = combat.Sounds.Pending;
        foreach (bool head in new[] { true, false })
        {
            session.Restart();
            void Hit(float damage, bool isHead)
            {
                guard.TakeHit(damage, isHead, Ear.WorldPosition, session.CollisionWorld);
                session.StepSimulation(MovementInputState.Zero, Step);
            }

            Hit(36, false);
            AssertTrue(cues.Any(c => c.Name == "say_hurt0"), "Missing hurt voice.");
            if (!head) Hit(36, false);
            Hit(head ? 100 : 36, head);
            AssertTrue(cues.Any(c => c.Name == "say_death0") == !head, "Death cry must depend on the final hit.");
            for (int i = 0; i < 300; i++) session.StepSimulation(MovementInputState.Zero, Step);
            AssertTrue(cues.Count(c => Takes.Fall.Contains(c.Name)) == 1, "Expected one ground contact.");
        }
    }

    private static void Reload()
    {
        var combat = Session().Combat!;
        var gun = combat.Weapon;
        var cues = combat.Sounds.Pending;
        void Check(bool dry)
        {
            while (gun.Magazine > (dry ? 0 : gun.Definition.MagazineCapacity - 1))
            {
                gun.Update(MovementInputState.Zero with { Fire = true }, Step);
            }

            for (int i = 0; i < 10; i++) gun.Update(MovementInputState.Zero, Step);
            cues.Clear();
            gun.Update(MovementInputState.Zero with { Fire = dry, ReloadPressed = !dry }, Step);
            while (gun.IsReloading) gun.Update(MovementInputState.Zero, Step);
            string[] expected = dry ? ["empty", "mag_release", "mag_out", "mag_in", "bolt"] : ["mag_release", "mag_out", "mag_in"];
            AssertTrue(cues.Select(c => c.Name).SequenceEqual(expected), "Wrong reload sequence.");
        }

        Check(false);
        Check(true);
    }

    private static void Silent()
    {
        var session = Session();
        var original = Console.Error;
        using var log = new StringWriter();
        try
        {
            Console.SetError(log);
            using var audio = new GameAudio(session, new AudioConfig(), () => throw new InvalidOperationException("no endpoint"));
            session.Combat!.Sounds.Speak("talk1_0_0");
            audio.Draw(Ear);
            audio.Draw(Ear);
            AssertTrue(session.Combat.Sounds.Pending.Count == 0, "Silent queue grew.");
        }
        finally
        {
            Console.SetError(original);
        }

        AssertTrue(log.ToString().Count(c => c == '\n') == 1, "Expected one diagnostic.");
    }

    private static void Allocations()
    {
        var session = Session();
        var sounds = session.Combat!.Sounds;
        var output = new Output();
        using var audio = new GameAudio(session, new AudioConfig(), () => output);
        long before = 0;
        for (int i = 0; i < 1100; i++)
        {
            if (i == 100) before = GC.GetAllocatedBytesForCurrentThread();
            sounds.GuardShot(Vector3.UnitX, 1f);
            if (i % 30 == 0)
            {
                sounds.Speak("talk1_0_0");
                if (i > 0) output.Stop(output.Find("talk1_0_0"));
            }

            audio.Draw(Ear);
        }

        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        AssertTrue(bytes == 0, $"Playback allocated {bytes} bytes.");
    }

    private static void Files()
    {
        string root = Path.Combine(OutpostAssets.Root, "Audio");
        string[] names = ["flow_close", "flow_distant", "flow_indoor",
            "wind", "radio", "slide", "thud", "whiz", "empty", "mag_release", "mag_out", "mag_in", "bolt",
            "say_body0", "say_contact0", "say_cover0", "say_death0", "say_down0", "say_hurt0", "say_lost0", "say_reload0", "say_what0",
            .. Takes.Rifle, "rifle_far0", "rifle_far1", .. Takes.GoshawkFar, "goshawk_close", "goshawk_distant", "goshawk_indoor",
            "pistol0", "pistol1", "pistol2", "magnum0", "magnum1", "magnum2", "sniper0", "sniper1", "sniper2", "smg_sd0", "smg_sd1", "smg_sd2", "marksman0", "marksman1", "marksman2",
            "shotgun0", "shotgun1", "shotgun2", "clip_out", "clip_in", "slide_home", "draw", "bolt_pull", "shell_bolt", .. Takes.ShellIn,
            .. Takes.Fall, .. Takes.Shell, .. Takes.Step, .. Takes.StepSand,
            .. Takes.Stone, .. Takes.Glass, .. Takes.Earth, .. Takes.Metal, .. Takes.Body, .. Takes.Head, .. Takes.Ricochet,
            "music_menu", "music_game", "menu_move", "menu_choose", "menu_back", "menu_deploy", "engine", "skid", "land",
            .. Enumerable.Range(0, 7).Select(i => $"brief1_{i}"), .. Enumerable.Range(0, 4).Select(i => $"radio1_{i}"),
            .. Directory.GetFiles(root, "talk*.ogg").Select(path => Path.GetFileNameWithoutExtension(path))];
        AssertTrue(names.Distinct().Count() == 174, "Incomplete Outpost audio bank.");
        foreach (string name in names)
        {
            using var clip = XAudioOutput.Decode(Path.Combine(root, name + ".ogg"));
            AssertTrue(clip.AudioBytes > 0 && clip.AsSpan<float>().ContainsAnyExcept(0f), $"Empty clip {name}.");
        }
    }
}
