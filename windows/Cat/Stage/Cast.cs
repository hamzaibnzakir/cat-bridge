using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Threading;

namespace DynamicIsland.Stage;

/// <summary>A character on the desktop: the cat or one of the heroes.</summary>
public interface IActor
{
    string Id { get; }
    string DisplayName { get; }
    bool IsHero { get; }
    /// Feet position, screen DIPs.
    Point Feet { get; }
    /// Roughly the body, screen DIPs (for aiming and hit sparks).
    Rect Body { get; }
    /// Free to start a sparring match (awake, not held, not already fighting, visible).
    bool Available { get; }
    void Say(string text, double seconds = 3);
    /// Something loud happened nearby (a shockwave, a blast).
    void Startle(Point from);
    /// Start sparring with this opponent.
    void Engage(IActor foe);
    /// An attack lands. Returns false if it was blocked or dodged.
    bool TakeHit(IActor from, double power, string kind);
    /// The match is over.
    void Disengage(bool won);
}

/// <summary>
/// Everyone on the desktop, so they can find each other, plus the referee who now and then pairs two heroes up for
/// a friendly sparring match (when that's switched on).
/// </summary>
public static class Cast
{
    static readonly List<IActor> _actors = new();
    static DispatcherTimer? _ref;
    static DateTime _nextMatch = DateTime.Now.AddSeconds(35);

    public static bool SparEnabled { get; set; } = true;
    public static IReadOnlyList<IActor> Actors => _actors;

    /// Where the action is (a fight), so bystanders can watch. Null when nothing's going on.
    public static Point? Hotspot { get; private set; }
    static DateTime _hotUntil;

    public static void Join(IActor a)
    {
        if (!_actors.Contains(a)) _actors.Add(a);
        if (_ref == null)
        {
            _ref = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _ref.Tick += (_, _) => Referee();
            _ref.Start();
        }
    }

    public static void Leave(IActor a)
    {
        _actors.Remove(a);
        foreach (var other in _actors.ToList()) if (other is IFighter f && f.Foe == a) other.Disengage(true);
        if (_actors.Count == 0) { _ref?.Stop(); _ref = null; }
    }

    public static void MarkAction(Point p, double seconds = 2)
    {
        Hotspot = p;
        _hotUntil = DateTime.Now.AddSeconds(seconds);
    }

    /// Everyone near a point gets startled (except the one who caused it).
    public static void Rumble(Point at, double radius, IActor? source)
    {
        foreach (var a in _actors.ToList())
        {
            if (a == source) continue;
            var f = a.Feet;
            if (Math.Abs(f.X - at.X) < radius && Math.Abs(f.Y - at.Y) < 60) a.Startle(at);
        }
    }

    public static IEnumerable<IActor> Heroes => _actors.Where(a => a.IsHero);

    /// Start a match between two named characters, or a random pair if one isn't given.
    public static bool StartMatch(IActor a, IActor? b = null)
    {
        b ??= _actors.Where(x => x.IsHero && x != a && x.Available).OrderBy(_ => Random.Shared.Next()).FirstOrDefault();
        if (b == null || !a.Available || !b.Available) return false;
        a.Engage(b);
        b.Engage(a);
        MarkAction(new Point((a.Feet.X + b.Feet.X) / 2, Math.Min(a.Feet.Y, b.Feet.Y)), 14);
        return true;
    }

    static void Referee()
    {
        if (Hotspot != null && DateTime.Now > _hotUntil) Hotspot = null;
        if (!SparEnabled || DateTime.Now < _nextMatch) return;
        _nextMatch = DateTime.Now.AddSeconds(Random.Shared.Next(70, 180));
        var free = _actors.Where(a => a.IsHero && a.Available).ToList();
        if (free.Count < 2) return;
        // only while you're around to enjoy it
        if (IdleSeconds() > 60) return;
        var a = free[Random.Shared.Next(free.Count)];
        StartMatch(a);
    }

    static double IdleSeconds()
    {
        var li = new LASTINPUTINFO { cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<LASTINPUTINFO>() };
        if (!GetLastInputInfo(ref li)) return 0;
        return unchecked((uint)Environment.TickCount - li.dwTime) / 1000.0;
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] struct LASTINPUTINFO { public uint cbSize, dwTime; }
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUTINFO i);
}

/// <summary>An actor that can be mid-fight.</summary>
public interface IFighter
{
    IActor? Foe { get; }
}
