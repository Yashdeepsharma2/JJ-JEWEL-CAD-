using JJ.JewelCad.RhinoInside.Windows.Policy;

internal static class ViewportLifecycleChecks
{
    private static int _passed;

    public static void Run()
    {
        SelectionChecks();
        LayoutChecks();
        FilterChecks();
        LifecycleChecks();
        Console.WriteLine($"PASS: {_passed} viewport-layout/filter/lifecycle policy checks; not native viewport evidence.");
    }

    private static void Case(string name, Action action)
    {
        try
        {
            action();
            _passed++;
        }
        catch (Exception error)
        {
            throw new InvalidOperationException("Viewport policy regression: " + name, error);
        }
    }

    private static void Expect(bool condition)
    {
        if (!condition) throw new Exception("Expected policy invariant was not preserved.");
    }

    private static void Refuse(Action action)
    {
        try { action(); }
        catch (ArgumentException) { return; }
        catch (InvalidOperationException) { return; }
        throw new Exception("Invalid transition/input accepted.");
    }

    private static void SelectionChecks()
    {
        foreach (var left in new[] { false, true })
        foreach (var shift in new[] { false, true })
        foreach (var control in new[] { false, true })
        foreach (var alt in new[] { false, true })
        {
            Case("selection modifier intent", () =>
            {
                var intent = ViewportSelectionPolicy.FromInput(left, shift, control, alt);
                Expect(intent.ShouldPick == (left && !alt));
                Expect(intent.Extend == (left && !alt && shift));
                Expect(intent.SubObjects == (left && !alt && control));
            });
        }
        Case("empty/native hit budget accepted", () => ViewportSelectionPolicy.ValidateHitCount(0));
        Case("maximum/native hit budget accepted", () => ViewportSelectionPolicy.ValidateHitCount(ViewportSelectionPolicy.MaximumHits));
        Case("negative native hit budget refused", () => Refuse(() => ViewportSelectionPolicy.ValidateHitCount(-1)));
        Case("excess native hit budget refused", () => Refuse(() => ViewportSelectionPolicy.ValidateHitCount(ViewportSelectionPolicy.MaximumHits + 1)));
    }

    private static void LayoutChecks()
    {
        Case("explicit layout actions are idempotent", () =>
        {
            var layout = new ViewportLayoutPolicy();
            layout.SetSingleView(false);
            Expect(layout.Revision == 0);
            layout.SetSingleView(true);
            var revision = layout.Revision;
            layout.SetSingleView(true);
            Expect(layout.Revision == revision);
            foreach (var role in layout.Views)
            {
                layout.Activate(role);
                Expect(layout.Capture().Single(item => item.Visible).View == role);
            }
            layout.SetSingleView(false);
            revision = layout.Revision;
            layout.SetSingleView(false);
            Expect(layout.Revision == revision && layout.Capture().All(item => item.Visible));
        });
        Case("repeated view switching preserves role placements", () =>
        {
            var layout = new ViewportLayoutPolicy();
            var original = layout.Capture();
            for (var index = 0; index < 200; index++)
            {
                layout.Activate(layout.Views[index % layout.Views.Count]);
                layout.SetSingleView(true);
                Expect(layout.Capture().Count(item => item.Visible) == 1);
                layout.SetSingleView(false);
                Expect(layout.Capture().Select(item => (item.View, item.Row, item.Column))
                    .SequenceEqual(original.Select(item => (item.View, item.Row, item.Column))));
            }
        });
        Case("initial active perspective", () =>
        {
            var layout = new ViewportLayoutPolicy();
            Expect(layout.Active == WorkspaceView.Perspective);
            Expect(!layout.IsSingleView && layout.Revision == 0);
        });
        Case("four roles unique", () =>
        {
            var layout = new ViewportLayoutPolicy();
            Expect(layout.Views.Count == 4 && layout.Views.Distinct().Count() == 4);
        });
        Case("four cells unique", () =>
        {
            var captured = new ViewportLayoutPolicy().Capture();
            Expect(captured.Select(item => (item.Row, item.Column)).Distinct().Count() == 4);
            Expect(captured.All(item => item.Visible && item.RowSpan == 1 && item.ColumnSpan == 1));
        });
        foreach (var role in Enum.GetValues<WorkspaceView>())
        {
            Case("maximize and restore " + role, () =>
            {
                var layout = new ViewportLayoutPolicy();
                var original = layout.Capture();
                layout.Activate(role);
                layout.Toggle();
                var maximized = layout.Capture();
                Expect(maximized.Count(item => item.Visible) == 1);
                var visible = maximized.Single(item => item.Visible);
                Expect(visible.View == role && visible.Row == 0 && visible.Column == 0);
                Expect(visible.RowSpan == 2 && visible.ColumnSpan == 2);
                layout.Toggle();
                var restored = layout.Capture();
                Expect(restored.All(item => item.Visible));
                foreach (var before in original)
                {
                    var after = restored.Single(item => item.View == before.View);
                    Expect(after.Row == before.Row && after.Column == before.Column);
                    Expect(after.RowSpan == 1 && after.ColumnSpan == 1);
                }
            });
            Case("switch active while maximized " + role, () =>
            {
                var layout = new ViewportLayoutPolicy();
                layout.Toggle();
                layout.Activate(role);
                Expect(layout.Capture().Single(item => item.Visible).View == role);
            });
        }
        Case("same-role activation does not fabricate revision", () =>
        {
            var layout = new ViewportLayoutPolicy();
            layout.Activate(WorkspaceView.Perspective);
            Expect(layout.Revision == 0);
        });
        Case("real layout changes advance revision", () =>
        {
            var layout = new ViewportLayoutPolicy();
            layout.Activate(WorkspaceView.Top);
            layout.Toggle();
            Expect(layout.Revision == 2);
        });
        Case("unsupported view refused", () => Refuse(() => new ViewportLayoutPolicy().Activate((WorkspaceView)99)));
        Case("captured placement remains immutable after later changes", () =>
        {
            var layout = new ViewportLayoutPolicy();
            var captured = layout.Capture();
            layout.Toggle();
            Expect(captured.All(item => item.Visible && item.RowSpan == 1));
        });
    }

    private static WorkspaceLayer Row(string path) => new(Guid.NewGuid(), path, true, false, false, false);

    private static void FilterChecks()
    {
        var rows = new[] { Row("Metal::Ring"), Row("Gem::Centre"), Row("Metal::Head"), Row("Metal::अंगूठी") };
        Case("empty filter preserves all layer identities", () =>
        {
            var result = ViewportLayoutPolicy.FilterLayers(rows, null);
            Expect(result.Select(item => item.Id).SequenceEqual(rows.Select(item => item.Id)));
        });
        Case("filter case insensitive", () =>
            Expect(ViewportLayoutPolicy.FilterLayers(rows, "METAL").Count == 3));
        Case("filter whitespace normalized", () =>
            Expect(ViewportLayoutPolicy.FilterLayers(rows, " Centre ").Single().Id == rows[1].Id));
        Case("filter nested path exact literal substring", () =>
            Expect(ViewportLayoutPolicy.FilterLayers(rows, "Metal::Head").Single().Id == rows[2].Id));
        Case("filter unicode supported", () =>
            Expect(ViewportLayoutPolicy.FilterLayers(rows, "अंगूठी").Single().Id == rows[3].Id));
        Case("no wildcard semantics", () =>
            Expect(ViewportLayoutPolicy.FilterLayers(rows, "*").Count == 0));
        Case("no regex semantics", () =>
            Expect(ViewportLayoutPolicy.FilterLayers(rows, ".*").Count == 0));
        Case("missing text returns empty not fabricated layer", () =>
            Expect(ViewportLayoutPolicy.FilterLayers(rows, "not-a-layer").Count == 0));
        Case("oversized filter refused", () =>
            Refuse(() => ViewportLayoutPolicy.FilterLayers(rows, new string('x', 161))));
        Case("control character filter refused", () =>
            Refuse(() => ViewportLayoutPolicy.FilterLayers(rows, "Metal\0Ring")));
        Case("filter source budget enforced", () =>
            Refuse(() => ViewportLayoutPolicy.FilterLayers(Enumerable.Range(0, 2001).Select(index => Row(index.ToString())), "")));
        Case("null layer source refused", () =>
            Refuse(() => ViewportLayoutPolicy.FilterLayers(null!, "")));
    }

    private static void LifecycleChecks()
    {
        Case("new lifetime can start", () =>
        {
            var lifetime = new HostLifetimePolicy();
            Expect(lifetime.CanStart && lifetime.State == HostLifetimeState.NotStarted);
        });
        Case("normal start running dispose", () =>
        {
            var lifetime = new HostLifetimePolicy();
            lifetime.BeginStart();
            Expect(lifetime.State == HostLifetimeState.Starting && !lifetime.CanStart);
            lifetime.MarkRunning();
            Expect(lifetime.State == HostLifetimeState.Running);
            lifetime.MarkDisposed();
            Expect(lifetime.State == HostLifetimeState.Disposed && !lifetime.CanStart);
        });
        Case("startup failure cannot restart", () =>
        {
            var lifetime = new HostLifetimePolicy();
            lifetime.BeginStart();
            lifetime.MarkFailed("startup.failure");
            Expect(lifetime.State == HostLifetimeState.Failed && lifetime.FailureCode == "startup.failure");
            Refuse(lifetime.BeginStart);
        });
        Case("runtime failure cannot restart", () =>
        {
            var lifetime = new HostLifetimePolicy();
            lifetime.BeginStart();
            lifetime.MarkRunning();
            lifetime.MarkFailed("runtime.failure");
            Refuse(lifetime.BeginStart);
        });
        Case("disposed lifetime cannot restart", () =>
        {
            var lifetime = new HostLifetimePolicy();
            lifetime.BeginStart();
            lifetime.MarkDisposed();
            Refuse(lifetime.BeginStart);
        });
        Case("running before start refused", () => Refuse(new HostLifetimePolicy().MarkRunning));
        Case("dispose before start refused", () => Refuse(new HostLifetimePolicy().MarkDisposed));
        Case("fail before start refused", () => Refuse(() => new HostLifetimePolicy().MarkFailed("failure")));
        Case("double start refused", () =>
        {
            var lifetime = new HostLifetimePolicy();
            lifetime.BeginStart();
            Refuse(lifetime.BeginStart);
        });
        Case("double running refused", () =>
        {
            var lifetime = new HostLifetimePolicy();
            lifetime.BeginStart();
            lifetime.MarkRunning();
            Refuse(lifetime.MarkRunning);
        });
        Case("double dispose idempotent", () =>
        {
            var lifetime = new HostLifetimePolicy();
            lifetime.BeginStart();
            lifetime.MarkDisposed();
            lifetime.MarkDisposed();
            Expect(lifetime.State == HostLifetimeState.Disposed);
        });
        foreach (var code in new[] { "", " ", "secret=value", "C:/private/file", "failure\nvalue", new string('a', 81) })
        {
            Case("failure-code validation", () =>
            {
                var lifetime = new HostLifetimePolicy();
                lifetime.BeginStart();
                Refuse(() => lifetime.MarkFailed(code));
                Expect(lifetime.State == HostLifetimeState.Starting);
            });
        }
    }
}
