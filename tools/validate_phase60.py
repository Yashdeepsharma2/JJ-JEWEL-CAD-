#!/usr/bin/env python3
"""Phase60 bounded studio integration SOURCE guards; not UI or Rhino runtime acceptance."""
from pathlib import Path
root=Path(__file__).resolve().parents[1]
def has(path,*tokens):
    s=(root/path).read_text()
    for t in tokens:assert t in s,(path,t)
has('src/Rhino/JJ.JewelCad.RhinoPlugin/Workspace/MasterDesignStudioPanel.cs','MasterDesignStudioPanel:LiveWorkspacePanel','NativeCadCommandCatalog.Commands','NativeCadCommandCatalog.UnavailableReason','NativeCadCommandDispatcher.Run','CadWorkflowReviewControls.Show','VisualParameterGraphControls.Show','ComponentDependencyControls.Show','Take(17)','Take(16)','CadExecutionReceiptHistory.Read','COPIED/MISMATCHED','NOT CHECKED HERE','if(key==_contextKey)return')
has('src/Rhino/JJ.JewelCad.RhinoPlugin/JJJewelCadPlugin.cs','typeof(MasterDesignStudioPanel)')
has('src/Rhino/JJ.JewelCad.RhinoPlugin/Commands/JJMasterStudioCommand.cs','JJMASTERSTUDIO','typeof(AiWorkshopPanel)','typeof(JewelleryPropertiesPanel)','permanent top ribbon/layout presets are not installed')
has('tests/JJ.JewelCad.Application.Tests/NativeCadCommandCatalogTests.cs','EveryDefinedNativeCommandHasOneRegistryRow','AllUnitRestrictedCommandsRefuseNonMillimetres','AllSelectionRestrictedCommandsRefuseMissingCategory')
panel=(root/'src/Rhino/JJ.JewelCad.RhinoPlugin/Workspace/MasterDesignStudioPanel.cs').read_text()
assert 'RunScript' not in panel and 'BeginUndoRecord' not in panel and 'new NativeCadCommandDefinition' not in panel
has('src/AI/JJ.JewelCad.AI/StudioReferenceSnapshot.cs','ObjectIds.Length>256','names.Distinct(StringComparer.Ordinal)','Missing(StudioReferenceSnapshot','text.Length>16000')
has('src/Rhino/JJ.JewelCad.RhinoPlugin/Workspace/StudioReferenceControls.cs','doc.Strings.SetString(Key,value)','doc.Strings.GetValue(Key)!=prior','Take(257)','WorkspaceRevision(doc)!=revision','RECOVERY REQUIRED','doc.Modified=true')
has('src/Rhino/JJ.JewelCad.RhinoPlugin/Workspace/MasterDesignStudioPanel.cs','WithDocument(StudioReferenceControls.Show)')
has('tests/JJ.JewelCad.Customer.Tests/StudioReferenceSnapshotTests.cs','MissingReferencesReported','DuplicatesRefused','UnknownFieldRefused','DuplicateFieldRefused')
print('PASS: Phase60 native studio hub/shared registry/selected receipt source guards. NOT complete studio or runtime evidence.')
