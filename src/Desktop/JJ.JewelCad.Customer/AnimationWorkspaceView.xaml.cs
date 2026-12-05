using System.Windows.Controls;

namespace JJ.JewelCad.Customer;

/// <summary>
/// The animation workspace view.
///
/// <para>No animation logic in the code-behind: every control binds to <see cref="AnimationWorkspaceViewModel"/>, so the workspace can
/// be driven and checked without a window.</para>
///
/// <para>The one thing this file does own is the playback clock, and it owns it deliberately. A timer inside a view model keeps firing
/// after the window closes, which is a leak and, in this project's history, the kind of thing that turns a paused sequence into one
/// that advances behind a dialog. A <see cref="System.Windows.Threading.DispatcherTimer"/> that starts when the control loads and stops
/// when it unloads cannot outlive the thing it drives.</para>
/// </summary>
public partial class AnimationWorkspaceView : UserControl
{
    private System.Windows.Threading.DispatcherTimer? _clock;
    private DateTime _lastTick;

    public AnimationWorkspaceView()
    {
        InitializeComponent();

        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    /// <summary>
    /// How far the playhead should advance in one tick.
    ///
    /// Derived from real elapsed time and the sequence's own frame rate, so a slow machine plays slower rather than playing at a
    /// different speed from the export. The conversion is the entire use of a clock here: the domain never sees a time value.
    /// </summary>
    private void OnTick(object? sender, EventArgs args)
    {
        if (DataContext is not AnimationWorkspaceViewModel model) return;

        var now = DateTime.UtcNow;
        var elapsed = now - _lastTick;
        _lastTick = now;

        if (model.Timeline is null || !model.IsPlaying) return;

        // Repaint at roughly 30 Hz: more often than that costs UI thread time for frames nobody can see, and the clock is coarse
        // enough that one frame per tick is the right granularity for a jewellery presentation.
        var frames = (int)Math.Round(elapsed.TotalSeconds * model.Timeline.Time.FramesPerSecond);
        if (frames <= 0) return;

        model.Advance(frames);
    }

    private void OnLoaded(object sender, System.Windows.RoutedEventArgs args)
    {
        _lastTick = DateTime.UtcNow;
        _clock ??= new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(1000d / 30d)
        };

        _clock.Tick -= OnTick;
        _clock.Tick += OnTick;
        _clock.Start();
    }

    private void OnUnloaded(object sender, System.Windows.RoutedEventArgs args) => _clock?.Stop();
}
