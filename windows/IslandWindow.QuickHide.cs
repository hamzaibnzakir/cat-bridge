using System;
using System.Windows;
using System.Windows.Threading;

namespace DynamicIsland;

/// <summary>
/// "Get out of my way for a moment": hides the island for a few seconds (10 by default) so you can click what's under it.
/// It comes back on its own, but never while the pointer is still where the island was, so it can't pop up over
/// the thing you're about to click. Right-click the pill, use the eye button in the open island, or the tray menu.
/// </summary>
public partial class IslandWindow
{
    bool _quickHidden;
    DateTime _quickHideUntil;
    Rect _quickHideArea;
    DispatcherTimer? _quickHideTimer;

    public void HideForAMoment()
    {
        _quickHideUntil = DateTime.Now.AddSeconds(Math.Clamp(_s.QuickHideSeconds, 3, 120));
        if (_quickHidden) return; // pressed again: just restart the countdown

        // remember where the pill is now (with room to spare) so it waits for the pointer to leave that spot
        _quickHideArea = IslandScreenRect();
        _quickHideArea.Inflate(40, 30);
        _quickHidden = true;
        _st.ForceCollapse();
        if (_keyboardOn) SetKeyboard(false, restoreFocus: true);
        Reconcile();
        ApplyVisibility();

        if (_quickHideTimer == null)
        {
            _quickHideTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            _quickHideTimer.Tick += (_, _) => QuickHideTick();
        }
        _quickHideTimer.Start();
    }

    void QuickHideTick()
    {
        if (!_quickHidden) { _quickHideTimer?.Stop(); return; }
        if (DateTime.Now < _quickHideUntil) return;
        if (GetCursorPos(out var c) && _quickHideArea.Contains(new Point(c.X, c.Y))) return; // still working under it
        EndQuickHide();
    }

    /// Bring it back now (any deliberate action: a hotkey, opening apps, a ping from the iPhone).
    void EndQuickHide()
    {
        _quickHideTimer?.Stop();
        if (!_quickHidden) return;
        _quickHidden = false;
        ApplyVisibility();
    }

    /// Undo any kind of hiding the person asked for.
    void Reveal()
    {
        if (_hidden) ToggleHidden();
        EndQuickHide();
    }

    Rect IslandScreenRect()
    {
        try
        {
            var tl = Island.PointToScreen(new Point(0, 0));
            var br = Island.PointToScreen(new Point(Island.ActualWidth, Island.ActualHeight));
            return new Rect(tl, br);
        }
        catch { return Rect.Empty; }
    }

    void QuickHide_Click(object sender, RoutedEventArgs e) { e.Handled = true; HideForAMoment(); }
}
