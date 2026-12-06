#!/usr/bin/env python3
"""Source guards only; not a C# build, behavioural test or physical geometry proof."""
from pathlib import Path
root=Path(__file__).resolve().parents[1]
def check(path, tokens):
    text=(root/path).read_text()
    for token in tokens:
        assert token in text, f'{path}: missing guard {token}'
check('src/Core/JJ.JewelCad.Domain/SmartComponents/JewelleryAssemblyPlan.cs',[
    'plan.SchemaVersion != 1','Unknown canonical attachment anchor','CanMateAt(',
    'Disconnected declared assembly graph','Cyclic assembly dependency','Unresolved dimensions',
    'Required user decisions','Attachment points do not coincide','Attachment axes are not collinear',
    'Edited shape parameters require regenerated anchor coordinates','AffectedNodes(',
    'General smart-library assembly execution is unavailable'])
check('src/Core/JJ.JewelCad.Domain/SmartComponents/SmartComponentDiscovery.cs',[
    'catalogue.Components','c.Generate(values)','c.ComponentId,c.Version','RequiredDependencyIds',
    'Unspecified values are example defaults'])
check('src/Core/JJ.JewelCad.Domain/AiDesign/JewelleryIntent.cs',[
    'JewelleryIntentFact','ExplicitFacts','explicit, unambiguous millimetre measurement required',
    'Original prompt must remain authoritative','No critical dimensions are inferred'])
check('src/Core/JJ.JewelCad.Domain/Components/ComponentAssembly.cs',['parentChain.Add(parent.Placement);'])
check('src/Rhino/JJ.JewelCad.RhinoPlugin/Workspace/AiWorkshopPanel.cs',[
    'Local intent / library availability audit','LOCAL TRIAGE ONLY','SmartComponentDiscovery.Find'])
print('PASS: Phase31 source guards for bounded intent/discovery/plan graph/attachment checks and local audit UI.')
print('NOT VERIFIED: C# compilation/tests, provider interpretation, real fit/connection, general assembly execution, review/regeneration or Rhino integration.')
