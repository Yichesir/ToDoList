# ToDoList public release specification

Version: 1.1.2. This public release preserves the existing white/gray UI, violet tasks, coral timer, checklist logo, task/goal CRUD, history, desktop-layer widget, independently pinned timer, stdio MCP, and local in-app update transaction.

## Publication and privacy
- Publish a new public repository named ToDoList under the authenticated owner. Do not publish the original local Git history.
- Use a GitHub noreply commit identity. Allowlist source, tests, generated branding and synthetic UI screenshots; exclude user data, backups, machine-specific reports, original reference images, local patch files, credentials and installation snapshots.
- Scan the full public Git history and the actual release executable/payload before uploading. Never emit credential values in reports.
- All local build/test/publish artifacts stay inside this project. Use the existing Windows .NET Framework compiler; no system environment installation.

## Distributable installer
- Release ToDoList-1.1.2-Setup.exe with SHA-256 checksums and source archive.
- Public binaries must not embed the development workspace path. Resolve the allowed installation/update workspace at runtime from a dedicated workspace marker or installer location; persist the chosen root in the installation ownership marker for subsequent updates, cached installers and uninstalls.
- Keep directory traversal/reparse protection, owned-installation checks, exact source PID verification, staged replacement, rollback and data preservation. Fail closed for malformed or inconsistent markers.
- Downloaded standalone installers install into a child directory beside the installer; source builds stay inside their checkout. No registry, PATH or system service modifications.
- Test install, repair, uninstall, custom-data preservation, update readiness and rollback in an isolated workspace whose path differs from the source checkout. Verify the packaged binary and payload contain no private build paths.

## Documentation
Provide an attractive Chinese README with the new logo, synthetic screenshots, download/build instructions, MIT license, MCP configuration using generic paths, release notes, security/reporting guidance and explicit current limitations. Do not publish local user task counts, backup identifiers or machine fingerprints.

## Validation status
Implementation and independent path-boundary review completed. 198 assertions and installer integration workflows passed, including a standalone workspace outside the source checkout. Earlier private builds use a different ownership-marker format and require fresh installation plus data-only migration; their local installations are not modified by this publication.
