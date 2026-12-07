#!/usr/bin/env python3
"""Source checks only; not graph/Rhino runtime acceptance."""
from pathlib import Path
root=Path(__file__).resolve().parents[1]
def has(path,*tokens):
    text=(root/path).read_text()
    for token in tokens:assert token in text,(path,token)
has('src/Core/JJ.JewelCad.Domain/VisualProgramming/VisualParameterGraph.cs','new ParametricDesignModel','CanConnect','Take(129)','Incompatible typed port','_model.TrySetValue','Derived nodes cannot be edited directly','Inputs=(Guid[])n.Inputs.Clone()')
has('src/Rhino/JJ.JewelCad.RhinoPlugin/Workspace/VisualParameterGraphControls.cs','VisualParameterGraph.CanConnect','no automatic','NO Rhino geometry','Delete dependent nodes first','Undo edit','Redo edit')
has('src/Rhino/JJ.JewelCad.RhinoPlugin/Workspace/AiWorkshopPanel.cs','VisualParameterGraphControls.Show(graphDoc)')
has('tests/JJ.JewelCad.Domain.Tests/VisualParameterGraphTests.cs','CycleRefused','BadUpdatePreservesValues','LengthNormalization','ParameterUpdateRecomputes','GeometryOrScriptOperationNotRegistered')
has('src/AI/JJ.JewelCad.AI/VisualParameterGraphJson.cs','Fields(root,','Fields(n,','allowIntegerValues:false','new VisualParameterGraph(graph.GraphId,graph.Nodes)','text.Length>160000')
has('src/Rhino/JJ.JewelCad.RhinoPlugin/Workspace/VisualParameterGraphControls.cs','VisualParameterGraphJson.Parse','VisualParameterGraphJson.Serialize','stream.Flush(true)','File.Move(temp,path,true)','undo.Clear();redo.Clear()')
has('src/AI/JJ.JewelCad.AI.RhinoBridge/JJ.JewelCad.AI.RhinoBridge.csproj','Shared/VisualParameterGraphJson.cs')
has('tests/JJ.JewelCad.Customer.Tests/VisualParameterGraphJsonTests.cs','RoundtripKeepsIdentityAndUnit','ScriptFieldRefused','DuplicateFieldRefused','IntegerEnumRefused','ImportedCycleRefused')
print('PASS: Phase58 bounded typed parameter-graph source guards; NOT C# tests, UI, preview or Rhino evidence.')
