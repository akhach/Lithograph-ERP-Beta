# Local release assembly and isolated frontend delivery (D2a–D2b, D3c.2)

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

**D3c.2 service dependencies.** Use the verifier from the matching reviewed revision. It requires the locked WindowsServices and ServiceController 10.0.16 packages, both top-level assemblies and the distinct `app/runtimes/win/lib/net10.0/System.ServiceProcess.ServiceController.dll`. Event Log dependencies supplied by the shared framework are not local payloads. Assembly requires the original cached `THIRD-PARTY-NOTICES.TXT` from both Microsoft packages; their identical bytes are checked and included once in `notices/dotnet-10.0.16-THIRD-PARTY-NOTICES.txt`, alongside the updated MIT attribution in `notices/managed.txt`. Service asset and notice hashes are checked independently of the local manifest. Changes to the reviewed package graph, versions, binaries or notice text require corresponding verifier review. This does not enable Office or verify native service operation.

Verify the directory (or a relocated copy) using **independently known** version, full clean Git SHA and, when available, the manifest digest reported by the trusted build:

```powershell
node <path-to-verifier>\release.mjs verify <directory> <version> <full-source-sha> <manifest-sha256>
```

`release-inventory.mjs` must be adjacent to the verifier. The verifier needs Node.js; the assembled app does not. The manifest inventories everything except the two inventory files. `SHA256SUMS` covers the same payload plus the manifest and does not hash itself. Their agreement checks consistency, not signing. A trusted manifest digest is needed to detect replacement of both inventories with newly computed checksums. The verifier expects a quiescent test-owned directory; it is not an installation permission or concurrency guard.

`release.test.mjs` uses a locally verified package as its fixture. Supply `LITHOGRAPH_TEST_RELEASE`, `LITHOGRAPH_TEST_VERSION`, `LITHOGRAPH_TEST_SOURCE` and `LITHOGRAPH_TEST_MANIFEST`, then run `node --test <path-to-verifier>\release.test.mjs` from a separate disposable directory. Tests mutate copies under Delta scratch, not the source package. The Node checks do not serve HTTP.

## D2b: in-memory HTTP verification only

`PackagedFrontend` is deliberately **not selected by any running profile**. Office remains disabled. Rehearsal still uses its own `frontend/dist`; Development and Testing retain their existing routing. The package component defaults to `AppContext.BaseDirectory` (`<release>/app`). No configuration key selects a directory. The isolated test composition supplies an equivalent absolute base and uses ASP.NET Core TestServer, not a network listener.

Verify the release independently first. The component checks the D2a inventory and local checksums for consistency and snapshots only `wwwroot/index.html` and inventoried flat `wwwroot/assets/*.js` and `*.css` payloads. It rejects unsafe directories, redirected or hard-linked inputs, missing references and changed bytes. It is Windows-specific and bounds individual reads at 32 MiB. Files added or replaced after loading are never picked up by a request. This is not a signature check, a full replacement for D2a verification, or protection against concurrent modification of an untrusted installation.

In the isolated pipeline, routing, authentication, CSRF and rate limiting precede the component; authorization still runs for selected endpoints. Only specific GET/HEAD asset and document endpoints are anonymous. Document paths mirror the production routes in `AppRoutes.tsx`, using GUIDs for entity IDs. Update both lists and their direct-navigation tests together. HTML must be explicitly acceptable and preferred over JSON. Query strings do not affect matching. Unknown paths return the standard error rather than a shell. No generic static file root or directory listing is registered.

After a standard solution build, use the following exact filters from the repository root. For the second command only, first copy the verified release into a fresh `$env:DELTA_SCRATCH_DIR\d2b-relocated`, verify that copy against the expected source, version and digest, then set `LITHOGRAPH_TEST_RELOCATED_FRONTEND=1` **in the test process only**. This flag gates a test, not any host behavior.

```powershell
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --no-build --no-restore --filter 'FullyQualifiedName~Lithograph.IntegrationTests.PackagedFrontendTests.'
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --no-build --no-restore --filter 'FullyQualifiedName=Lithograph.IntegrationTests.RelocatedFrontendTests.VerifiedReleaseServesItsOwnIndexAndReferencedAssets'
```

The latter serves real packaged bytes through the test build of the component. Neither check launches the published application, verifies browser rendering, connects to PostgreSQL or establishes operational readiness.
