using System;

namespace JJ.JewelCad.RhinoInside.Windows;

/// <summary>Owner window must ask before closing; disposal alone never constitutes discard consent.</summary>
public interface IEmbeddedRhinoSession : IDisposable
{
    bool CanOpenDocument { get; }
    bool CanSaveDocument { get; }
    void OpenDocument();
    void SaveDocument(bool saveAs);
    bool RequestClose();
}
