#!/usr/bin/env python3
"""Phase30 SOURCE acceptance guards; never a geometry, .NET, UI, or Rhino runtime test."""
from pathlib import Path
import re,xml.etree.ElementTree as E
r=Path(__file__).resolve().parents[1]
d=(r/'src/Core/JJ.JewelCad.Domain/SmartComponents/SmartJewelleryComponent.cs').read_text()
for token in ['class SmartJewelleryComponent','StandardComponentLibrary.CreateAll()','_source.BuildAt(typed)','_source.BuildMesh()','Unknown exact component ID/version','Missing component definition dependency','Cyclic component dependency','Every exact schema parameter']: assert token in d,token
assert 'System.Text.Json' not in d
j=(r/'src/Shared/SmartComponents/SmartComponentJson.cs').read_text()
for token in ['UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow','CheckDuplicates','MigrateV0','ParseManifest','SerializeManifest','Missing configuration field','Manifest omits a required definition dependency']:assert token in j,token
h=r/'src/Rhino/JJ.JewelCad.RhinoPlugin'
host=(h/'Workspace/SmartComponentHost.cs').read_text()
for token in ['GeometryBase.GeometryEquals','baseline.Parts[0]','Duplicate instance identity','Category !=','Dependencies.Any','NativeFinishingReview.ReviewAndCommit','WorkspaceRevision(document) != expectedRevision']: assert token in host,token
ui=(h/'Workspace/SmartComponentLibraryPanel.cs').read_text()
for token in ['_category','_search','_thumbnail.Paint','DrawThumbnail','_favourites','_recents','SmartComponentParameterDialog','SaveConfiguration','LoadConfiguration','ParseManifest']:assert token in ui,token
assert 'NOT Rhino verification' in ui
plugin=(h/'JJJewelCadPlugin.cs').read_text();assert 'Panels.RegisterPanel(this, typeof(SmartComponentLibraryPanel)' in plugin
ai=(r/'src/AI/JJ.JewelCad.AI/NativeToolProposal.cs').read_text();assert 'ValidateLibrary' in ai and 'SmartComponentCatalogue.Standard().Components' in ai
executor=(h/'Workspace/NativeToolProposalExecutor.cs').read_text();assert 'case NativeProposalTool.LibraryComponent' in executor and 'SmartComponentHost.Execute' in executor
assert 'RunScript' not in host+ui+executor
scripts=[s.text for s in E.parse(h/'Resources/JJ-JEWEL-CAD.rui').findall('.//script')];assert scripts.count('! _JJSMARTLIBRARY')==1 and len(scripts)==32
for path in [h/'JJ.JewelCad.RhinoPlugin.csproj',r/'src/Infrastructure/JJ.JewelCad.Infrastructure/JJ.JewelCad.Infrastructure.csproj']:
 for e in E.parse(path).findall('.//Compile'):
  if 'SmartComponentJson' in e.attrib['Include']: assert (path.parent/e.attrib['Include']).resolve().is_file()
print('PASS: Phase30 canonical smart adapters, exact schema/version and JSON/manifest guards, real host preparation/review, conservative identity/dependency edits, browser and closed AI ID resolution source wiring.')
print('NOT VERIFIED: .NET builds/tests, actual domain mesh outcomes, Eto thumbnails/UI, Rhino insertion/edit/undo/material/save/reopen, provider output or complete Phase30 coverage.')
