#!/usr/bin/env python3
"""Source guard only, no Rhino/.NET or round-trip acceptance."""
from pathlib import Path
import xml.etree.ElementTree as E
r=Path(__file__).resolve().parents[1];h=r/'src/Rhino/JJ.JewelCad.RhinoPlugin'
def require(path,terms):
 text=path.read_text()
 for term in terms:assert term in text,(path,term)
require(r/'src/Core/JJ.JewelCad.Domain/Interoperability/CadInteroperability.cs',['class CadImportRequest','class CadExportRequest','CadCapabilityRegistry','RuntimeReadVerified=>false','RuntimeWriteVerified=>false','25.4','Explicit export approval','Invalid scope/targets'])
require(h/'Workspace/NativeCadFileExchange.cs',['File3dm.Read','GeometryBase.GeometryEquals','File.Move(temporary,request.Path)','WorkspaceRevision(doc)!=revision','ModelUnitSystem!=Units(request.Units)','ObjectId','item.Attributes.Name!=source.Name','finally','No coordinate transform'])
require(h/'Workspace/CadFileWorkspacePanel.cs',['read/export','READ-ONLY inspection','No document replacement','NativeCadFileExchange.Export','Full import workflow remains pending'])
require(h/'RhinoExportService.cs',['implicit replacement is forbidden'])
require(h/'Workspace/AiWorkshopPanel.cs',['Natural-language conversion plans are not wired yet','typeof(CadFileWorkspacePanel)'])
require(h/'JJJewelCadPlugin.cs',['typeof(CadFileWorkspacePanel)'])
assert '! _JJCADFILES' in [n.text for n in E.parse(h/'Resources/JJ-JEWEL-CAD.rui').findall('.//script')]
print('PASS: Phase40 typed contracts/capability limitations/unit math, native inspection/export source checks, no-overwrite guard, workspace/menu and LEFT navigation.')
print('NOT VERIFIED: C# type/API resolution, executed C# tests, installed translators, live import, native or mesh round trips, metadata preservation, geometry scaling, UI/progress/cancellation or AI request generation. Full Phase40 acceptance NOT achieved.')
