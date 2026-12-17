# RABBENT Next Steps

See `FINAL_ACCEPTANCE_REPORT.md` for the requirement-by-requirement audit and `IMPLEMENTATION_STATUS.md` for verified implementation and test evidence.

1. Locate/provide the original RABBENT project assignment so assignment-specific features can be mapped; it was not present in the repository or checked handoff files.
2. Configure a restricted Google Maps browser key and permitted Web/WebView origins, then verify map clicks, geolocation, reverse geocoding, quotas, and manual fallback in the intended deployment.
3. Run full create/read/update/delete browser acceptance for each admin resource against a disposable SQL Server database. Current audit rendered and loaded all eleven modules, but did not mutate every resource.
4. Perform an interactive MAUI Windows sign-in/session-restore/protected-route check (current evidence is build/startup only). Re-run `scripts/Smoke-Web.ps1` and browser checks after any further UI/auth changes.
5. Perform deployment-specific verification: HTTPS, exact CORS origins, persistent/protected shared Data Protection keys, secret rotation, rate limits under load, OWASP review/scans, and backup/restore.
6. Decide whether native Android/iOS clients, a payment gateway, or a packaged/MSIX Windows delivery are required. The checked-in MAUI target is Windows and checkout uses cash on delivery.

Latest local evidence (2026-12-14): unit tests 11/11 passed; SQL integration 1/1 passed (isolated DB); `Api-Acceptance.ps1` passed (`Rabbent_FinalAcceptance_089d1226`, dropped); `Smoke-Web.ps1` passed with real auth flow (`Rabbent_SmokeWeb_1`, dropped); MAUI launched and responded against isolated DB (`Rabbent_MauiValidation_7f9c21`, dropped). No existing database data was changed or removed.
