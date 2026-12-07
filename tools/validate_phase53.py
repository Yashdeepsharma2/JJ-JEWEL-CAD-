#!/usr/bin/env python3
"""Phase53 partial SOURCE guard; no C#/provider/Rhino runtime proof."""
from pathlib import Path
r=Path(__file__).resolve().parents[1]
def has(path,*terms):
 s=(r/path).read_text()
 for term in terms:assert term in s,(path,term)
has('src/Core/JJ.JewelCad.Domain/Personalization/DesignPreferenceProfile.cs','expectedVersion!=Version','explicitOrLockedFacets.Contains','PreferenceWeight.None','consentedChoices.Count<3','consentedChoices.Distinct().Count()!=1','suggestion only, not a CAD constraint','preferences.Count>64')
has('src/AI/JJ.JewelCad.AI/DesignPreferenceStore.cs','SaveApprovedAsync','DeleteApprovedAsync','FileShare.None','expectedStoredVersion','File.Move(temporary,path,true)','if(!userConsented)','resolution.Applied.Count==0','stream.Length>32000')
has('tests/JJ.JewelCad.Domain.Tests/DesignPreferenceTests.cs','ExplicitInstructionsWin','RingDoesNotLeakToPendant','SingleActionNeverLearns','InjectedInstructionsRefused')
has('tests/JJ.JewelCad.Customer.Tests/DesignPreferenceStoreTests.cs','SaveReloadDelete','StaleSaveDoesNotOverwrite','NoConsentNoProviderContext')
has('src/Rhino/JJ.JewelCad.RhinoPlugin/Workspace/DesignPreferenceControls.cs','SaveApprovedAsync','LoadAsync','DeleteApprovedAsync','_share.Checked=false','RequestContext','p.Facet==PreferenceFacet.Style')
has('src/Rhino/JJ.JewelCad.RhinoPlugin/Workspace/AiWorkshopPanel.cs','new DesignPreferenceControls(layout)','_designPreferences.RequestContext()')
print('PASS: Phase53 partial profile/resolution/storage SOURCE guards. NOT VERIFIED: compile/tests, durable runtime results, personalized provider/CAD generation or full adaptive studio.')
