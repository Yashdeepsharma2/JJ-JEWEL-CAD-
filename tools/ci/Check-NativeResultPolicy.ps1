# Synthetic TRX policy checks only; this script never loads Rhino.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'NativeResultPolicy.ps1')
$methods = @(
    'NativeDocumentChecks.LoadedRuntimeIsRhino8',
    'NativeDocumentChecks.SyntheticClosedMeshHasExpectedVolume',
    'NativeDocumentChecks.SyntheticAnnulusBooleanHasExpectedVolume',
    'NativeDocumentChecks.NativeWriteAndReadRetainIdentityLayerUnitsAndGeometry',
    'NativeExportSelectionChecks.OriginallyEmptySelectionIsRestoredToEmpty',
    'NativeExportSelectionChecks.MissingTargetRefusesBeforeChangingExistingSelection',
    'NativeExportSelectionChecks.LockedTargetIsNotSilentlyOmitted',
    'NativeArchiveMeasurementChecks.ArchiveBoundsUseActualStoredUnits',
    'NativeArchiveMeasurementChecks.ArchiveBoundsUseActualStoredUnits',
    'NativeArchiveMeasurementChecks.ArchiveBoundsUseActualStoredUnits',
    'NativeArchiveMeasurementChecks.ArchiveBoundsUseActualStoredUnits',
    'NativeArchiveMeasurementChecks.ArchiveBoundsUseActualStoredUnits',
    'NativeArchiveMeasurementChecks.UnitlessArchiveDoesNotClaimMillimetreDimensions',
    'NativeArchiveMeasurementChecks.EmptyArchiveAndOtherExtensionsAreNotVerified'
)
$definitions = ''; $results = ''
for ($i = 0; $i -lt $methods.Count; $i++) {
    $class, $method = $methods[$i].Split('.')
    $definitions += "<UnitTest id='case$i'><TestMethod className='JJ.JewelCad.RhinoChecks.$class' name='$method'/></UnitTest>"
    $results += "<UnitTestResult testId='case$i' outcome='Passed'/>"
}
$valid = "<TestRun xmlns='http://microsoft.com/schemas/VisualStudio/TeamTest/2010'><TestDefinitions>$definitions</TestDefinitions><Results>$results</Results><ResultSummary outcome='Completed'><Counters total='14' executed='14' passed='14'/></ResultSummary></TestRun>"
$directory = Join-Path ([IO.Path]::GetTempPath()) ('JJ-TrxPolicy-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory $directory | Out-Null
try {
    $path = Join-Path $directory 'synthetic.trx'
    [IO.File]::WriteAllText($path, $valid)
    Assert-JJNativeTestResults -Path $path
    $invalid = @(
        $valid.Replace("passed='14'", "passed='3'"),
        $valid.Replace("testId='case12'", "testId='case11'"),
        $valid.Replace("outcome='Passed'", "outcome='NotExecuted'"),
        $valid.Replace('NativeExportSelectionChecks', 'UnrelatedFixture'),
        $valid.Replace("id='case12'", "id='case11'"),
        $valid.Replace('UnitlessArchiveDoesNotClaimMillimetreDimensions', 'ArchiveBoundsUseActualStoredUnits'),
        $valid.Replace("<UnitTestResult testId='case12' outcome='Passed'/>", ''),
        $valid.Replace("outcome='Completed'", "outcome='Failed'"),
        ('<!DOCTYPE x [<!ENTITY x "bad">]>' + $valid)
    )
    foreach ($text in $invalid) {
        [IO.File]::WriteAllText($path, $text)
        $refused = $false
        try { Assert-JJNativeTestResults -Path $path } catch { $refused = $true }
        if (!$refused) { throw 'Invalid synthetic TRX incorrectly accepted.' }
    }
    Write-Host 'PASS: valid 14-case synthetic TRX accepted; nine incomplete/duplicate/foreign/failed/DTD cases refused. NOT Rhino runtime evidence.'
} finally { Remove-Item -LiteralPath $directory -Recurse -Force }
