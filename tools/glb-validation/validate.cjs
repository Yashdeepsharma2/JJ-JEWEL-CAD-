#!/usr/bin/env node
'use strict';
// Offline structural check only. Worker limits are not a security sandbox.
const fs = require('node:fs');
const path = require('node:path');
const { Worker, isMainThread, parentPort, workerData } = require('node:worker_threads');
const MAX_BYTES = 32 * 1024 * 1024;

if (isMainThread) {
  if (process.argv.length !== 3) {
    console.error('Usage: node tools/glb-validation/validate.cjs preview.glb');
    process.exit(2);
  }
  const worker = new Worker(__filename, {
    workerData: process.argv[2], resourceLimits: { maxOldGenerationSizeMb: 128 }
  });
  let reported = false;
  const timer = setTimeout(() => {
    reported = true;
    console.error('GLB validation timed out; no validation success.');
    process.exitCode = 1;
    worker.terminate();
  }, 15000);
  worker.once('message', report => {
    reported = true;
    clearTimeout(timer);
    console.log(JSON.stringify(report));
    process.exitCode = report.structurallyValid === true ? 0 : 1;
  });
  worker.once('error', () => {
    clearTimeout(timer);
    reported = true;
    console.error('GLB validation failed; no validation success.');
    process.exitCode = 1;
  });
  worker.once('exit', code => {
    clearTimeout(timer);
    if (!reported || code !== 0) process.exitCode = 1;
  });
} else {
  (async () => {
    if (path.extname(workerData).toLowerCase() !== '.glb') throw new Error('GLB only');
    const before = fs.lstatSync(workerData, { bigint: true });
    if (!before.isFile() || before.size < 20n || before.size > BigInt(MAX_BYTES)) throw new Error('File budget');
    const fd = fs.openSync(workerData, fs.constants.O_RDONLY | (fs.constants.O_NOFOLLOW || 0));
    let bytes;
    try {
      const opened = fs.fstatSync(fd, { bigint: true });
      if (opened.ino !== before.ino || opened.dev !== before.dev) throw new Error('Identity changed');
      // Bounded read even if another process appends after the initial size check.
      const buffer = Buffer.alloc(Number(before.size) + 1);
      let read = 0, n;
      while (read < buffer.length && (n = fs.readSync(fd, buffer, read, buffer.length - read, null)) > 0) read += n;
      const after = fs.fstatSync(fd, { bigint: true });
      const current = fs.lstatSync(workerData, { bigint: true });
      for (const state of [after, current]) {
        for (const key of ['ino', 'dev', 'size', 'mtimeNs', 'ctimeNs']) {
          if (state[key] !== before[key]) throw new Error('File changed');
        }
      }
      if (read !== Number(before.size)) throw new Error('Read changed');
      bytes = buffer.subarray(0, read);
    } finally { fs.closeSync(fd); }
    if (bytes.toString('ascii', 0, 4) !== 'glTF') throw new Error('Header');
    const validator = require('gltf-validator');
    let externalRequested = false;
    const report = await validator.validateBytes(new Uint8Array(bytes), {
      format: 'glb', maxIssues: 100,
      externalResourceFunction: () => {
        externalRequested = true;
        return Promise.reject(new Error('External resources disabled'));
      }
    });
    parentPort.postMessage({
      validator: validator.version(), structurallyValid: report.issues.numErrors === 0 && !externalRequested,
      errors: report.issues.numErrors, warnings: report.issues.numWarnings,
      externalResourcesRefused: externalRequested,
      issues: report.issues.messages.map(issue => ({ code: issue.code, severity: issue.severity })),
      limitation: 'Structural validation of captured bytes only. Not viewer, CAD precision, manufacturing or runtime verification.'
    });
  })().catch(() => { throw new Error('Local GLB validation refused'); });
}
