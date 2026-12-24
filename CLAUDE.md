# Claude Code — start here

Implement Good Family and Good.Family.Client as a production project, not a disposable proof of concept.

1. Read AGENTS.md, README.md and every document linked there.
2. Check out this repository and sibling Good.Frame (phillipfisher/Good.Frame); read its AGENTS.md, CLAUDE.md and integration/catalog documents. Consult phillipfisher/GoodPixel on main for the actual tooling and existing app signing/package identifiers. Do not modify GoodPixel in this initial project.
3. Start with phase 1 in docs/IMPLEMENTATION.md. Agree on stable IDs, client API boundaries, storage versioning, and two separately installed validation apps together with Good.Frame. Create the solution/project skeleton with a reproducible local package feed and useful tests.
4. Implement phase 2 platform slice first. Demonstrate profile visibility and write/read consistency across the admin app and two independently packaged hosts, including relaunch, upgrade, uninstallation and Android standalone fallback. Document actual evidence or explicit blockers.
5. Complete phases 3–8 iteratively. Finish an independently buildable/testable increment before proceeding, update docs/STATUS.md with evidence, and coordinate changes in both repos. Do not fake art, platform results, release status or supported features.
6. Run appropriate builds/tests and present a concise summary, test outputs, risks, and any decisions needed. Commit to main and push; the owner does not want PRs. Do not publish apps or packages automatically.

For local co-development, use an explicitly configured local NuGet feed or documented conditional project-reference arrangement. Never make a released package depend on a sibling filesystem path. The public package contract lives here; Good.Frame owns the framework adapter. No circular references.
