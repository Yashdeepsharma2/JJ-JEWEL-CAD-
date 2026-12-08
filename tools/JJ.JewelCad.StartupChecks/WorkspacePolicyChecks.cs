using JJ.JewelCad.RhinoInside.Windows.Policy;

internal static class WorkspacePolicyChecks
{
    private static int _passed;

    public static void Run()
    {
        CheckPaths();
        CheckContracts();
        CheckSave();
        CheckOpen();
        CheckClose();
        CheckLayers();
        CheckReentryAndFailures();
        Console.WriteLine($"PASS: {_passed} embedded-workspace policy checks. Fake backend policy evidence only, NOT Rhino SDK/runtime evidence.");
    }

    private static void Case(string name, Action test)
    {
        try
        {
            test();
            _passed++;
            Console.WriteLine("  policy: " + name);
        }
        catch (Exception error)
        {
            throw new InvalidOperationException("Policy regression: " + name, error);
        }
    }

    private static void Expect(bool condition, string message = "Expected condition not met")
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void Reject(Action action)
    {
        try { action(); }
        catch (ArgumentException) { return; }
        catch (InvalidOperationException) { return; }
        throw new Exception("Invalid input was accepted.");
    }

    private static (Backend Native, Prompts Ui, WorkspaceCoordinator Policy) Fixture()
    {
        var native = new Backend();
        var ui = new Prompts();
        return (native, ui, new WorkspaceCoordinator(native, ui, () => native.Licensed));
    }

    private static void CheckPaths()
    {
        foreach (var path in new[] { @"C:\Jewellery\ring.3dm", @"D:\models\मेरी अंगूठी.3dm", "C:/models/UPPER.3DM" })
            Case("valid path " + path, () => Expect(WorkspacePathPolicy.Validate(path) == path));
        foreach (var path in new[]
        {
            "", " ", "ring.3dm", @"C:ring.3dm", @"\ring.3dm", "https://example.com/ring.3dm",
            @"\\server\share\ring.3dm", "//server/share/ring.3dm", @"\\?\C:\ring.3dm",
            @"C:\models\..\ring.3dm", @"C:\.\ring.3dm", @"C:\models\\ring.3dm",
            @"C:\ring.3dm:payload", @"C:\ring.exe", @"C:\ring.3dm.exe", @"C:\ring.*",
            @"C:\ri?ng.3dm", @"C:\ri|ng.3dm", @"C:\<ring>.3dm", "C:\\ring\n.3dm",
            @" C:\ring.3dm", @"C:\ring.3dm ", @"C:\space \ring.3dm", @"C:\dot.\ring.3dm",
            @"C:\CON.3dm", @"C:\PRN\ring.3dm", @"C:\NUL.3dm", @"C:\AUX.3dm",
            @"C:\COM1.3dm", @"C:\LPT9.3dm", "C:/folder/", "C:/ring.3dm/"
        })
            Case("reject path " + path.Replace('\n', ' '), () => Reject(() => WorkspacePathPolicy.Validate(path)));
        Case("null path rejected", () => Reject(() => WorkspacePathPolicy.Validate(null)));
        Case("long path rejected", () => Reject(() => WorkspacePathPolicy.Validate("C:/" + new string('a', 241) + ".3dm")));
        Case("same file normalizes slash and casing", () => Expect(WorkspacePathPolicy.SameFile(@"C:\Ring.3dm", "c:/ring.3dm")));
        Case("null paths not same", () => Expect(!WorkspacePathPolicy.SameFile(null, null)));
        Case("different files not same", () => Expect(!WorkspacePathPolicy.SameFile("C:/a.3dm", "C:/b.3dm")));
    }

    private static void CheckContracts()
    {
        Case("context requires nonzero document", () => Reject(() => new WorkspaceContext(0, "revision")));
        Case("context requires revision", () => Reject(() => new WorkspaceContext(1, "")));
        Case("different document refuses match", () => Expect(!new WorkspaceContext(1, "a").Matches(new WorkspaceContext(2, "a"))));
        Case("different revision refuses match", () => Expect(!new WorkspaceContext(1, "a").Matches(new WorkspaceContext(1, "b"))));
        Case("exact context matches", () => Expect(new WorkspaceContext(1, "a").Matches(new WorkspaceContext(1, "a"))));
        Case("null context not matched", () => Expect(!new WorkspaceContext(1, "a").Matches(null)));
        Case("layer ID required", () => Reject(() => new WorkspaceLayer(Guid.Empty, "Metal", true, false, false, false)));
        Case("layer path required", () => Reject(() => new WorkspaceLayer(Guid.NewGuid(), "", true, false, false, false)));
        Case("duplicate layer IDs refused", () =>
        {
            var layer = Layer();
            Reject(() => new WorkspaceSnapshot(new WorkspaceContext(1, "a"), null, false, new[] { layer, layer }));
        });
        Case("multiple current layers refused", () => Reject(() => new WorkspaceSnapshot(new WorkspaceContext(1, "a"), null, false,
            new[] { Layer(current: true), Layer(current: true) })));
        Case("layer budget refuses partial list", () => Reject(() => new WorkspaceSnapshot(new WorkspaceContext(1, "a"), null, false,
            Enumerable.Range(0, 2001).Select(_ => Layer()))));
        Case("snapshot copies caller collection", () =>
        {
            var source = new List<WorkspaceLayer> { Layer() };
            var snapshot = new WorkspaceSnapshot(new WorkspaceContext(1, "a"), null, false, source);
            source.Clear();
            Expect(snapshot.Layers.Count == 1);
        });
        Case("layer state label exposes source flags", () =>
        {
            var label = Layer(locked: true, current: true, reference: true).StateLabel;
            Expect(label.Contains("●") && label.Contains("locked") && label.Contains("reference"));
        });
    }

    private static void CheckSave()
    {
        Case("save existing native document", () =>
        {
            var f = Fixture();
            Expect(f.Policy.Save().Succeeded);
            Expect(f.Native.Saves == 1 && !f.Native.Modified);
        });
        Case("save unnamed document asks path", () =>
        {
            var f = Fixture(); f.Native.Path = null;
            Expect(f.Policy.Save().Succeeded && f.Ui.PathPrompts == 1);
        });
        Case("save-as always asks path", () =>
        {
            var f = Fixture(); Expect(f.Policy.Save(true).Succeeded && f.Ui.PathPrompts == 1);
        });
        Case("cancel save preserves dirty state", () =>
        {
            var f = Fixture(); f.Ui.SavePath = null;
            Expect(f.Policy.Save(true).Cancelled && f.Native.Saves == 0 && f.Native.Modified);
        });
        Case("invalid save path never reaches backend", () =>
        {
            var f = Fixture(); f.Ui.SavePath = "bad.exe";
            Expect(!f.Policy.Save(true).Succeeded && f.Native.Saves == 0);
        });
        Case("overwrite declined", () =>
        {
            var f = Fixture(); f.Native.Files.Add(f.Ui.SavePath!); f.Ui.Overwrite = false;
            Expect(f.Policy.Save(true).Cancelled && f.Native.Saves == 0 && f.Ui.OverwritePrompts == 1);
        });
        Case("overwrite approved", () =>
        {
            var f = Fixture(); f.Native.Files.Add(f.Ui.SavePath!);
            Expect(f.Policy.Save(true).Succeeded && f.Ui.OverwritePrompts == 1);
        });
        Case("same-path save does not prompt overwrite", () =>
        {
            var f = Fixture(); Expect(f.Policy.Save().Succeeded && f.Ui.OverwritePrompts == 0);
        });
        Case("revision changes during path dialog", () =>
        {
            var f = Fixture(); f.Ui.OnChoosePath = () => f.Native.Revision++;
            Expect(!f.Policy.Save(true).Succeeded && f.Native.Saves == 0);
        });
        Case("document changes during overwrite approval", () =>
        {
            var f = Fixture(); f.Native.Files.Add(f.Ui.SavePath!); f.Ui.OnOverwrite = () => f.Native.Document++;
            Expect(!f.Policy.Save(true).Succeeded && f.Native.Saves == 0);
        });
        Case("native save false never success", () =>
        {
            var f = Fixture(); f.Native.SaveSucceeds = false;
            Expect(!f.Policy.Save().Succeeded && f.Native.Modified);
        });
        Case("save dirty flag postcondition", () =>
        {
            var f = Fixture(); f.Native.SaveLeavesDirty = true;
            Expect(!f.Policy.Save().Succeeded);
        });
        Case("save path postcondition", () =>
        {
            var f = Fixture(); f.Native.SaveWrongPath = true;
            Expect(!f.Policy.Save(true).Succeeded);
        });
        Case("save file-exists postcondition", () =>
        {
            var f = Fixture(); f.Native.Files.Clear(); f.Native.SaveCreatesFile = false;
            Expect(!f.Policy.Save().Succeeded);
        });
        Case("save document identity postcondition", () =>
        {
            var f = Fixture(); f.Native.OnSave = () => f.Native.Document++;
            Expect(!f.Policy.Save().Succeeded);
        });
    }

    private static void CheckOpen()
    {
        Case("open clean document", () =>
        {
            var f = Fixture(); f.Native.Modified = false;
            Expect(f.Policy.Open(Backend.OtherFile).Succeeded && f.Native.Opens == 1 && f.Ui.UnsavedPrompts == 0);
        });
        Case("missing file refused", () =>
        {
            var f = Fixture(); Expect(!f.Policy.Open("C:/missing.3dm").Succeeded && f.Native.Opens == 0);
        });
        Case("same active file not reopened", () =>
        {
            var f = Fixture(); Expect(f.Policy.Open(f.Native.Path!).Cancelled && f.Native.Opens == 0);
        });
        Case("cancel open on dirty doc", () =>
        {
            var f = Fixture(); f.Ui.Decision = UnsavedDecision.Cancel;
            Expect(f.Policy.Open(Backend.OtherFile).Cancelled && f.Native.Opens == 0 && f.Native.Modified);
        });
        Case("explicit discard before open does not clear dirty early", () =>
        {
            var f = Fixture(); f.Ui.Decision = UnsavedDecision.Discard;
            f.Native.OnOpen = () => Expect(f.Native.Modified, "Dirty flag was cleared before native open.");
            Expect(f.Policy.Open(Backend.OtherFile).Succeeded);
        });
        Case("save before open", () =>
        {
            var f = Fixture(); f.Ui.Decision = UnsavedDecision.Save;
            Expect(f.Policy.Open(Backend.OtherFile).Succeeded && f.Native.Saves == 1 && f.Native.Opens == 1);
        });
        Case("failed save blocks open", () =>
        {
            var f = Fixture(); f.Ui.Decision = UnsavedDecision.Save; f.Native.SaveSucceeds = false;
            Expect(!f.Policy.Open(Backend.OtherFile).Succeeded && f.Native.Opens == 0);
        });
        Case("cancelled save blocks open", () =>
        {
            var f = Fixture(); f.Native.Path = null; f.Ui.Decision = UnsavedDecision.Save; f.Ui.SavePath = null;
            Expect(f.Policy.Open(Backend.OtherFile).Cancelled && f.Native.Opens == 0);
        });
        Case("document changed while dirty prompt open", () =>
        {
            var f = Fixture(); f.Ui.OnUnsaved = () => f.Native.Document++;
            Expect(!f.Policy.Open(Backend.OtherFile).Succeeded && f.Native.Opens == 0);
        });
        Case("revision changed while dirty prompt open", () =>
        {
            var f = Fixture(); f.Ui.OnUnsaved = () => f.Native.Revision++;
            Expect(!f.Policy.Open(Backend.OtherFile).Succeeded && f.Native.Opens == 0);
        });
        Case("file disappears after approval", () =>
        {
            var f = Fixture(); f.Ui.OnUnsaved = () => f.Native.Files.Remove(Backend.OtherFile);
            Expect(!f.Policy.Open(Backend.OtherFile).Succeeded && f.Native.Opens == 0);
        });
        Case("native open false not success", () =>
        {
            var f = Fixture(); f.Native.OpenSucceeds = false;
            Expect(!f.Policy.Open(Backend.OtherFile).Succeeded);
        });
        Case("open path postcondition", () =>
        {
            var f = Fixture(); f.Native.OpenWrongPath = true;
            Expect(!f.Policy.Open(Backend.OtherFile).Succeeded);
        });
        Case("unsupported unsaved decision fails closed", () =>
        {
            var f = Fixture(); f.Ui.Decision = (UnsavedDecision)999;
            Expect(f.Policy.Open(Backend.OtherFile).Cancelled && f.Native.Opens == 0);
        });
    }

    private static void CheckClose()
    {
        Case("clean close does not prompt or save", () =>
        {
            var f = Fixture(); f.Native.Modified = false;
            Expect(f.Policy.PrepareClose().Succeeded && f.Ui.UnsavedPrompts == 0 && f.Native.Saves == 0);
        });
        Case("dirty close cancel preserves document", () =>
        {
            var f = Fixture(); f.Ui.Decision = UnsavedDecision.Cancel;
            Expect(f.Policy.PrepareClose().Cancelled && f.Native.Modified && f.Native.Saves == 0);
        });
        Case("close discard explicit without dirty-flag suppression", () =>
        {
            var f = Fixture(); f.Ui.Decision = UnsavedDecision.Discard;
            Expect(f.Policy.PrepareClose().Succeeded && f.Native.Modified && f.Native.Saves == 0);
        });
        Case("close save confirmed", () =>
        {
            var f = Fixture(); f.Ui.Decision = UnsavedDecision.Save;
            Expect(f.Policy.PrepareClose().Succeeded && !f.Native.Modified && f.Native.Saves == 1);
        });
        Case("close save failed blocks shutdown", () =>
        {
            var f = Fixture(); f.Ui.Decision = UnsavedDecision.Save; f.Native.SaveSucceeds = false;
            Expect(!f.Policy.PrepareClose().Succeeded && f.Native.Modified);
        });
        Case("close save cancelled blocks shutdown", () =>
        {
            var f = Fixture(); f.Native.Path = null; f.Ui.SavePath = null; f.Ui.Decision = UnsavedDecision.Save;
            Expect(f.Policy.PrepareClose().Cancelled);
        });
        Case("document switched during close prompt blocks shutdown", () =>
        {
            var f = Fixture(); f.Ui.OnUnsaved = () => f.Native.Document++;
            Expect(!f.Policy.PrepareClose().Succeeded);
        });
    }

    private static void CheckLayers()
    {
        foreach (var action in Enum.GetValues<LayerChange>())
            Case("layer action postcondition " + action, () =>
            {
                var f = Fixture();
                var layer = Layer(locked: action == LayerChange.Unlock);
                f.Native.Layers = new[] { layer };
                Expect(f.Policy.ChangeLayer(f.Native.Capture(), layer.Id, action).Succeeded);
                Expect(f.Native.LayerWrites == 1 && f.Ui.LayerPrompts == 1);
            });
        Case("layer edit needs plan", () =>
        {
            var f = Fixture(); f.Native.Licensed = false;
            Expect(!f.Policy.ChangeLayer(f.Native.Capture(), f.Native.Layers[0].Id, LayerChange.Hide).Succeeded && f.Native.LayerWrites == 0);
        });
        Case("plan loss during confirmation refuses edit", () =>
        {
            var f = Fixture(); f.Ui.OnLayer = () => f.Native.Licensed = false;
            Expect(!f.Policy.ChangeLayer(f.Native.Capture(), f.Native.Layers[0].Id, LayerChange.Hide).Succeeded && f.Native.LayerWrites == 0);
        });
        Case("layer edit cancellation", () =>
        {
            var f = Fixture(); f.Ui.LayerConsent = false;
            Expect(f.Policy.ChangeLayer(f.Native.Capture(), f.Native.Layers[0].Id, LayerChange.Hide).Cancelled && f.Native.LayerWrites == 0);
        });
        Case("stale layer revision rejected", () =>
        {
            var f = Fixture(); var shown = f.Native.Capture(); f.Native.Revision++;
            Expect(!f.Policy.ChangeLayer(shown, f.Native.Layers[0].Id, LayerChange.Hide).Succeeded && f.Native.LayerWrites == 0);
        });
        Case("changed document identity rejected", () =>
        {
            var f = Fixture(); var shown = f.Native.Capture(); f.Native.Document++;
            Expect(!f.Policy.ChangeLayer(shown, f.Native.Layers[0].Id, LayerChange.Hide).Succeeded && f.Native.LayerWrites == 0);
        });
        Case("missing layer ID rejected", () =>
        {
            var f = Fixture();
            Expect(!f.Policy.ChangeLayer(f.Native.Capture(), Guid.NewGuid(), LayerChange.Hide).Succeeded && f.Native.LayerWrites == 0);
        });
        Case("unsupported layer action rejected", () =>
        {
            var f = Fixture();
            Expect(!f.Policy.ChangeLayer(f.Native.Capture(), f.Native.Layers[0].Id, (LayerChange)999).Succeeded && f.Native.LayerWrites == 0);
        });
        foreach (var action in Enum.GetValues<LayerChange>())
            Case("reference layer refused " + action, () => Expect(WorkspaceCoordinator.LayerRefusal(Layer(reference: true), action) is not null));
        foreach (var action in new[] { LayerChange.Hide, LayerChange.Lock })
            Case("current layer protected " + action, () => Expect(WorkspaceCoordinator.LayerRefusal(Layer(current: true), action) is not null));
        foreach (var action in new[] { LayerChange.Show, LayerChange.Hide, LayerChange.Lock, LayerChange.MakeCurrent })
            Case("locked layer protected " + action, () => Expect(WorkspaceCoordinator.LayerRefusal(Layer(locked: true), action) is not null));
        Case("hidden layer cannot become current", () => Expect(WorkspaceCoordinator.LayerRefusal(Layer(visible: false), LayerChange.MakeCurrent) is not null));
        Case("layer changed during approval", () =>
        {
            var f = Fixture(); f.Ui.OnLayer = () => f.Native.Revision++;
            Expect(!f.Policy.ChangeLayer(f.Native.Capture(), f.Native.Layers[0].Id, LayerChange.Hide).Succeeded && f.Native.LayerWrites == 0);
        });
        Case("native refusal not layer success", () =>
        {
            var f = Fixture(); f.Native.LayerSucceeds = false;
            Expect(!f.Policy.ChangeLayer(f.Native.Capture(), f.Native.Layers[0].Id, LayerChange.Hide).Succeeded);
        });
        Case("missing native layer postcondition not success", () =>
        {
            var f = Fixture(); f.Native.LayerLeavesUnchanged = true;
            Expect(!f.Policy.ChangeLayer(f.Native.Capture(), f.Native.Layers[0].Id, LayerChange.Hide).Succeeded);
        });
    }

    private static void CheckReentryAndFailures()
    {
        Case("reentrant operation refused without blocking outer save", () =>
        {
            var f = Fixture();
            f.Native.OnSave = () => Expect(!f.Policy.Save().Succeeded && f.Policy.IsBusy);
            Expect(f.Policy.Save().Succeeded && f.Native.Saves == 1 && !f.Policy.IsBusy);
        });
        Case("native exception fails closed and resets busy guard", () =>
        {
            var f = Fixture(); f.Native.OnSave = () => throw new IOException("Synthetic failure");
            Expect(!f.Policy.Save().Succeeded && !f.Policy.IsBusy);
            f.Native.OnSave = null;
            Expect(f.Policy.Save().Succeeded);
        });
        Case("prompt exception fails closed and resets busy guard", () =>
        {
            var f = Fixture(); f.Ui.OnUnsaved = () => throw new InvalidOperationException("Synthetic prompt failure");
            Expect(!f.Policy.PrepareClose().Succeeded && !f.Policy.IsBusy);
        });
        Case("null backend rejected", () => Reject(() => new WorkspaceCoordinator(null!, new Prompts(), () => true)));
        Case("null prompts rejected", () => Reject(() => new WorkspaceCoordinator(new Backend(), null!, () => true)));
        Case("null authorization rejected", () => Reject(() => new WorkspaceCoordinator(new Backend(), new Prompts(), null!)));
    }

    private static WorkspaceLayer Layer(bool visible = true, bool locked = false, bool reference = false, bool current = false) =>
        new(Guid.NewGuid(), "Metal::Ring", visible, locked, reference, current);

    private sealed class Prompts : IWorkspacePrompts
    {
        public UnsavedDecision Decision = UnsavedDecision.Discard;
        public string? SavePath = "C:/saved.3dm";
        public bool Overwrite = true;
        public bool LayerConsent = true;
        public int PathPrompts;
        public int UnsavedPrompts;
        public int OverwritePrompts;
        public int LayerPrompts;
        public Action? OnChoosePath;
        public Action? OnUnsaved;
        public Action? OnOverwrite;
        public Action? OnLayer;

        public UnsavedDecision DecideUnsaved(string operation, WorkspaceSnapshot snapshot)
        {
            UnsavedPrompts++;
            OnUnsaved?.Invoke();
            return Decision;
        }

        public string? ChooseSavePath(string? existingPath)
        {
            PathPrompts++;
            OnChoosePath?.Invoke();
            return SavePath;
        }

        public bool ConfirmOverwrite(string path)
        {
            OverwritePrompts++;
            OnOverwrite?.Invoke();
            return Overwrite;
        }

        public bool ConfirmLayerChange(WorkspaceLayer layer, LayerChange change)
        {
            LayerPrompts++;
            OnLayer?.Invoke();
            return LayerConsent;
        }
    }

    private sealed class Backend : IWorkspaceBackend
    {
        public const string OtherFile = "C:/other.3dm";
        public uint Document = 1;
        public int Revision = 1;
        public string? Path = "C:/original.3dm";
        public bool Modified = true;
        public bool Licensed = true;
        public WorkspaceLayer[] Layers = { Layer() };
        public readonly HashSet<string> Files = new(StringComparer.OrdinalIgnoreCase) { "C:/original.3dm", OtherFile };
        public bool SaveSucceeds = true;
        public bool SaveLeavesDirty;
        public bool SaveWrongPath;
        public bool SaveCreatesFile = true;
        public bool OpenSucceeds = true;
        public bool OpenWrongPath;
        public bool LayerSucceeds = true;
        public bool LayerLeavesUnchanged;
        public int Saves;
        public int Opens;
        public int LayerWrites;
        public Action? OnSave;
        public Action? OnOpen;

        public WorkspaceSnapshot Capture() => new(new WorkspaceContext(Document, Revision.ToString()), Path, Modified, Layers);
        public bool FileExists(string path) => Files.Contains(path);

        public bool Save(string path, WorkspaceContext expected)
        {
            Expect(expected.Matches(Capture().Context), "Stale native save reached backend.");
            Saves++;
            OnSave?.Invoke();
            if (!SaveSucceeds) return false;
            if (SaveCreatesFile) Files.Add(path);
            if (!SaveWrongPath) Path = path;
            Modified = SaveLeavesDirty;
            Revision++;
            return true;
        }

        public bool Open(string path, WorkspaceContext expected)
        {
            Expect(expected.Matches(Capture().Context), "Stale native open reached backend.");
            Opens++;
            OnOpen?.Invoke();
            if (!OpenSucceeds) return false;
            Document++;
            Revision++;
            Path = OpenWrongPath ? "C:/unexpected.3dm" : path;
            Modified = false;
            return true;
        }

        public bool ChangeLayer(Guid layerId, LayerChange change, WorkspaceContext expected)
        {
            Expect(expected.Matches(Capture().Context), "Stale native layer edit reached backend.");
            LayerWrites++;
            if (!LayerSucceeds) return false;
            if (LayerLeavesUnchanged) return true;
            Layers = Layers.Select(layer => new WorkspaceLayer(layer.Id, layer.Path,
                layer.Id == layerId && change is LayerChange.Show or LayerChange.Hide ? change == LayerChange.Show : layer.Visible,
                layer.Id == layerId && change is LayerChange.Lock or LayerChange.Unlock ? change == LayerChange.Lock : layer.Locked,
                layer.Reference,
                change == LayerChange.MakeCurrent ? layer.Id == layerId : layer.Current)).ToArray();
            Modified = true;
            Revision++;
            return true;
        }
    }
}
