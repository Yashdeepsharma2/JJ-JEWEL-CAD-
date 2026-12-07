#!/usr/bin/env python3
"""Native history/feed safety SOURCE guards only; no actual undo/recovery evidence."""
from pathlib import Path
root=Path(__file__).resolve().parents[1]
def has(path,*tokens):
    s=(root/path).read_text()
    for token in tokens:assert token in s,(path,token)
has('src/Core/JJ.JewelCad.Domain/History/NativeUndoReview.cs','approved.NextUndoSerial!=current.NextUndoSerial','approved.DocumentId!=current.DocumentId','current.RecordingActive','current.UndoActive','current.RedoActive')
has('src/Rhino/JJ.JewelCad.RhinoPlugin/Workspace/OperationHistoryPanel.cs','NativeUndoReview.Validate(action,captured,Capture(doc))','doc.Undo():doc.Redo()','NOT the selected historical event','WorkspaceChanges(document,_cursor)','feed.HistoryTruncated','_rows.Count>200','No successful action claimed','Undo/redo availability: UNKNOWN')
has('src/Rhino/JJ.JewelCad.RhinoPlugin/JJJewelCadPlugin.cs','WorkspaceChanges(RhinoDoc document','typeof(OperationHistoryPanel)')
has('tests/JJ.JewelCad.Domain.Tests/NativeUndoReviewTests.cs','ChangedUndoSerialRefused','WrongDocumentRefused','RecordingActiveRefused','ChangedRevisionRefused')
s=(root/'src/Rhino/JJ.JewelCad.RhinoPlugin/Workspace/OperationHistoryPanel.cs').read_text()
assert 'doc.BeginUndoRecord(' not in s and 'RunScript' not in s and 'ClearUndoRecords(' not in s
print('PASS: Phase67 actual-feed/native sequential undo safety SOURCE guards. NOT genuine undo, checkpoints or recovery acceptance.')
