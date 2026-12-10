using System;
using System.Collections.Generic;
using System.Linq;

namespace JJ.JewelCad.RhinoInside.Windows.Policy;

/// <summary>Deterministic four-view placement. Never changes cameras to fake a differently labelled projection.</summary>
public sealed class ViewportPlacement
{
    internal ViewportPlacement(WorkspaceView view, int row, int column, int rowSpan, int columnSpan, bool visible)
    {
        View = view;
        Row = row;
        Column = column;
        RowSpan = rowSpan;
        ColumnSpan = columnSpan;
        Visible = visible;
    }

    public WorkspaceView View { get; }
    public int Row { get; }
    public int Column { get; }
    public int RowSpan { get; }
    public int ColumnSpan { get; }
    public bool Visible { get; }
}

public sealed class ViewportLayoutPolicy
{
    private static readonly WorkspaceView[] Order =
    {
        WorkspaceView.Top,
        WorkspaceView.Perspective,
        WorkspaceView.Front,
        WorkspaceView.Right
    };

    public WorkspaceView Active { get; private set; } = WorkspaceView.Perspective;
    public bool IsSingleView { get; private set; }
    public int Revision { get; private set; }
    public IReadOnlyList<WorkspaceView> Views => Array.AsReadOnly(Order);

    public void Activate(WorkspaceView view)
    {
        Validate(view);
        if (Active == view) return;
        Active = view;
        Revision++;
    }

    public void Toggle() => SetSingleView(!IsSingleView);

    public void SetSingleView(bool single)
    {
        if (IsSingleView == single) return;
        IsSingleView = single;
        Revision++;
    }

    public IReadOnlyList<ViewportPlacement> Capture()
    {
        var result = new ViewportPlacement[Order.Length];
        for (var index = 0; index < Order.Length; index++)
        {
            result[index] = IsSingleView
                ? new ViewportPlacement(Order[index], 0, 0, 2, 2, Order[index] == Active)
                : new ViewportPlacement(Order[index], index / 2, index % 2, 1, 1, true);
        }
        return Array.AsReadOnly(result);
    }

    public static IReadOnlyList<WorkspaceLayer> FilterLayers(IEnumerable<WorkspaceLayer> source, string? query)
    {
        if (source is null) throw new ArgumentNullException(nameof(source));
        query = query?.Trim() ?? string.Empty;
        if (query.Length > 160) throw new ArgumentException("Layer filter exceeds 160 characters.", nameof(query));
        if (query.Any(char.IsControl)) throw new ArgumentException("Control characters in layer filter.", nameof(query));
        var rows = source.Take(WorkspaceSnapshot.MaximumLayers + 1).ToArray();
        if (rows.Length > WorkspaceSnapshot.MaximumLayers)
            throw new InvalidOperationException("Layer filter refuses a silently truncated source.");
        return Array.AsReadOnly(rows.Where(layer => query.Length == 0 ||
            layer.Path.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0).ToArray());
    }

    private static void Validate(WorkspaceView view)
    {
        if (!Enum.IsDefined(typeof(WorkspaceView), view))
            throw new ArgumentException("Unsupported viewport role.", nameof(view));
    }
}
