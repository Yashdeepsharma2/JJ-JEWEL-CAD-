using System;

namespace JJ.JewelCad.RhinoInside.Windows;

/// <summary>Owner window must ask before closing; disposal alone never constitutes discard consent.</summary>
public interface IEmbeddedRhinoSession : IDisposable
{
    bool RequestClose();
}
