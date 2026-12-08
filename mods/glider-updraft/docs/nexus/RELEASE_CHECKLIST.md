# Nexus Mods release checklist

- [x] Record version 1.2.0, the server installation scope, and the Kiln requirement in the project and publishing drafts.
- [x] Document the dedicated-server checks and the distinction between simulated and joined clients.
- [x] Check the rebuilt ZIP against the project using [Test-Package.ps1](../../scripts/Test-Package.ps1).
- [x] Verify the rebuilt ZIP on a disposable Windows dedicated server. The config example matched all 49 defaults, simulated clients passed the window checks, and ten hot reloads left zero leaked contexts.
- [ ] Confirm the settings window's appearance and flight behavior with a real joined client.
- [ ] Preview the [short description](SHORT_DESCRIPTION.txt) (145 characters) and [BBCode description](DESCRIPTION.bbcode) in the Nexus Mods upload form.
- [ ] Confirm the listing details and file before publishing.

These publishing files are drafts for the author to review.
