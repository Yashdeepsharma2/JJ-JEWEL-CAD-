# Result evidence only: never starts Rhino, activates licensing or treats compile-only as runtime proof.
function Assert-JJNativeTestResults {
    param([Parameter(Mandatory = $true)][string]$Path)
    $settings = [Xml.XmlReaderSettings]::new()
    $settings.DtdProcessing = [Xml.DtdProcessing]::Prohibit
    $settings.XmlResolver = $null
    $settings.MaxCharactersInDocument = 4194304
    $reader = [Xml.XmlReader]::Create($Path, $settings)
    try {
        $document = [Xml.XmlDocument]::new()
        $document.XmlResolver = $null
        $document.Load($reader)
    } finally { $reader.Dispose() }
    $ns = [Xml.XmlNamespaceManager]::new($document.NameTable)
    $ns.AddNamespace('t', 'http://microsoft.com/schemas/VisualStudio/TeamTest/2010')
    $expected = @{
        'NativeDocumentChecks.LoadedRuntimeIsRhino8' = 1
        'NativeDocumentChecks.SyntheticClosedMeshHasExpectedVolume' = 1
        'NativeDocumentChecks.SyntheticAnnulusBooleanHasExpectedVolume' = 1
        'NativeDocumentChecks.NativeWriteAndReadRetainIdentityLayerUnitsAndGeometry' = 1
        'NativeExportSelectionChecks.OriginallyEmptySelectionIsRestoredToEmpty' = 1
        'NativeExportSelectionChecks.MissingTargetRefusesBeforeChangingExistingSelection' = 1
        'NativeExportSelectionChecks.LockedTargetIsNotSilentlyOmitted' = 1
        'NativeArchiveMeasurementChecks.ArchiveBoundsUseActualStoredUnits' = 5
        'NativeArchiveMeasurementChecks.UnitlessArchiveDoesNotClaimMillimetreDimensions' = 1
        'NativeArchiveMeasurementChecks.EmptyArchiveAndOtherExtensionsAreNotVerified' = 1
    }
    $summary = $document.SelectSingleNode('/t:TestRun/t:ResultSummary', $ns)
    $counters = $document.SelectSingleNode('/t:TestRun/t:ResultSummary/t:Counters', $ns)
    if (!$summary -or !$counters -or $summary.GetAttribute('outcome') -ne 'Completed') { throw 'Missing/failed native result summary.' }
    foreach ($key in @('total', 'executed', 'passed')) {
        if ($counters.GetAttribute($key) -cne '14') { throw 'All 14 expected native cases must execute and pass.' }
    }
    foreach ($key in @('failed', 'error', 'timeout', 'aborted', 'inconclusive', 'notExecuted', 'notRunnable', 'disconnected', 'warning', 'pending')) {
        if ($counters.HasAttribute($key) -and $counters.GetAttribute($key) -cne '0') { throw 'Native counters include non-passing results.' }
    }
    $definitions = @{}
    foreach ($test in $document.SelectNodes('/t:TestRun/t:TestDefinitions/t:UnitTest', $ns)) {
        $id = $test.GetAttribute('id')
        $method = $test.SelectSingleNode('t:TestMethod', $ns)
        if (!$id -or $definitions.ContainsKey($id) -or !$method) { throw 'Invalid/duplicate native test definition.' }
        $class = ($method.GetAttribute('className') -split ',')[0].Trim()
        if (!$class.StartsWith('JJ.JewelCad.RhinoChecks.', [StringComparison]::Ordinal)) { throw 'Unexpected native fixture namespace.' }
        $name = ($method.GetAttribute('name') -split '\(')[0].Trim()
        $key = $class.Substring('JJ.JewelCad.RhinoChecks.'.Length) + '.' + $name
        if (!$expected.ContainsKey($key)) { throw 'Unexpected native fixture/method.' }
        $definitions[$id] = $key
    }
    if ($definitions.Count -ne 14) { throw 'Expected 14 unique native test definitions.' }
    $seen = @{}
    $counts = @{}
    $results = $document.SelectNodes('/t:TestRun/t:Results/t:UnitTestResult', $ns)
    if ($results.Count -ne 14) { throw 'Expected 14 individual native test results.' }
    foreach ($result in $results) {
        $id = $result.GetAttribute('testId')
        if (!$definitions.ContainsKey($id) -or $seen.ContainsKey($id) -or $result.GetAttribute('outcome') -ne 'Passed') {
            throw 'Missing/duplicate/failed native result.'
        }
        $seen[$id] = $true
        $key = $definitions[$id]
        $counts[$key] = 1 + [int]$counts[$key]
    }
    foreach ($key in $expected.Keys) {
        if ([int]$counts[$key] -ne $expected[$key]) { throw "Native fixture case count mismatch: $key" }
    }
}
