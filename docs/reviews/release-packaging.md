# Local release assembly (D2a)

See [A-DEP-11…13](../spec/03_DECISION_REGISTER.md#a-dep--independent-application-releases-z1-d2). This is local packaging verification, not an installation or distribution process. Do not start the application to verify the package.

From a clean committed worker checkout on Windows with the existing locked dependencies cached, run:

```powershell
node scripts/release.mjs build 0.1.0-beta.1
```

The script requires the task's `DELTA_SCRATCH_DIR` under the local system temporary directory; it accepts no arbitrary assembly destination. It exports the committed inputs into a fresh ignored `.local` directory in the checkout. Existing worktree builds, local Vite settings, npm settings and `node_modules` are not used. In the export it runs an offline locked npm install (no lifecycle scripts) and the existing production build, then a locked offline NuGet restore and framework-dependent Release publish. The fresh export needs restored assets; the existing cache is reused, not refreshed. Missing cached dependencies stop assembly. A versioned directory appears under scratch only after the complete package verifies. A pre-existing versioned path is not overwritten.

```text
LithographERP-Beta-<version>/
  app/                 SDK runtime files and safe base defaults
    wwwroot/           compiled index and assets only
  notices/             dependency notices, outside the web root
  release-manifest.json
  SHA256SUMS
  RELEASE-INFO.txt
```

The SDK dependency metadata drives the runtime file set. The assembler excludes IIS `web.config`, Development/Rehearsal settings and native PDBs from the observed SDK output; unfamiliar publish output stops assembly. The package keeps the RID-neutral SDK layout and its pre-existing native assets. This does not certify all architectures or choose office hardware. Frontend licenses are produced by Vite only in the release build, and never placed in `wwwroot`.

Verify the directory (or a relocated copy) using **independently known** version, full clean Git SHA and, when available, the manifest digest reported by the trusted build:

```powershell
node <path-to-verifier>\release.mjs verify <directory> <version> <full-source-sha> <manifest-sha256>
```

`release-inventory.mjs` must be adjacent to the verifier. The verifier needs Node.js; the assembled app does not. The manifest inventories everything except the two inventory files. `SHA256SUMS` covers the same payload plus the manifest and does not hash itself. Their agreement checks consistency, not signing. A trusted manifest digest is needed to detect replacement of both inventories with newly computed checksums. The verifier expects a quiescent test-owned directory; it is not an installation permission or concurrency guard.

`release.test.mjs` uses a locally verified package as its fixture. Supply `LITHOGRAPH_TEST_RELEASE`, `LITHOGRAPH_TEST_VERSION`, `LITHOGRAPH_TEST_SOURCE` and `LITHOGRAPH_TEST_MANIFEST`, then run `node --test <path-to-verifier>\release.test.mjs` from a separate disposable directory. Tests mutate copies under Delta scratch, not the source package. No test serves HTTP. D2b must separately verify package-relative serving, SPA fallback and routing/security boundaries.
