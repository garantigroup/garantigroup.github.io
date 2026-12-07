# Garanti Admin Desktop (Windows)

Native WinForms + Microsoft Edge WebView2 wrapper. Existing admin UI and website login remain unchanged. The host only loads https://garantigroup.github.io/admin.html and uses the existing Cloudflare Worker API at https://garanti-api.sulikoananidze999.workers.dev/api/.

## Build on Windows
Install .NET 8 SDK and Microsoft Edge WebView2 Evergreen Runtime (usually present on Windows 11). In PowerShell, from repository root:
```powershell
powershell -ExecutionPolicy Bypass -File .\desktop\build.ps1
```
Run desktop\publish\Garanti.Admin.exe. Distribute the entire publish directory, not the executable alone. The app is an unsigned development build; this is not a signed installer.

## Behavior
- First launch: existing website email/password; after the dashboard is authenticated and the server validates the session, draw a pattern twice (minimum five unique points).
- Next launches: unlock with pattern. DPAPI CurrentUser protects the saved server session and salted PBKDF2 pattern verifier in the Windows account's LocalAppData.
- Exactly one hour after a successful unlock, the web panel is hidden and navigated to a blank page. Correct pattern plus a valid server session are required to reopen it. Five wrong attempts trigger a five-minute cooldown. Expired/revoked server sessions require normal sign-in.
- After initial enrollment/unlock, the process polls the authenticated orders and AI requests endpoints every 30 seconds, even when minimized or pattern-locked. The first successful response establishes a baseline. New order IDs and newly detected phone numbers in chat generate Windows notifications; actual phone numbers are not displayed in notifications. Duplicate IDs/phone pairs are recorded in the protected profile. No alerts while the process is closed; the latest API page may not include all missed events. Windows notification settings can suppress alerts.
- Existing website updates are loaded from the live page automatically. Native wrapper changes require replacing the publish directory. Do not delete the LocalAppData profile unless intentionally resetting authentication.

## Boundaries
Pattern is a local convenience lock, not a replacement for server authentication or an independent security boundary against code running as the same Windows user. A real deployment needs server session expiry/revocation, HTTPS, secure workstation accounts, and preferably signed binaries. Never store a password in this wrapper. No changes to website files, database, or API authorization.

## Release verification (required)
On Windows verify build and runtime, first sign-in, wrong credentials, five wrong patterns, one-hour lock, restart, logout/reset, revoked session, new order, chat phone added to an existing inquiry, notification deduplication, minimized and locked behavior. Verify the live API response shapes: orders is an array with id/status, ai-requests has requests with id/phone. If the deployed API has pagination or different routes, adapt the polling implementation before production. No actual live admin credentials or Windows execution were used when authoring this starter.
