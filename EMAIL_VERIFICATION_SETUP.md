# CellarS email verification

New accounts receive a 24-hour verification link. The link opens a confirmation page, and the account becomes verified only after the user presses **Verify email**. Pending accounts cannot sign in. The app can request a new link from its verification notice.

In Development, the backend writes the verification link to its application log. No email credentials are needed locally.

For Azure App Service, set these application settings. Keep the SMTP username and password in App Service settings or Key Vault; do not commit them.

| Setting | Example |
| --- | --- |
| `Email__Smtp__Host` | SMTP host from your email provider |
| `Email__Smtp__Port` | `587` |
| `Email__Smtp__Username` | SMTP username |
| `Email__Smtp__Password` | SMTP password or provider API key |
| `Email__Smtp__EnableSsl` | `true` |
| `Email__From` | Verified sender address |
| `Email__VerificationBaseUrl` | `https://<app-host>/api/auth/verify-email` |
| `Email__VerificationLifetimeHours` | `24` |
| `Email__PasswordResetBaseUrl` | `https://<app-host>/api/auth/reset-password` |

Password reset links expire after 30 minutes and can be used once. Set the explicit reset URL above in production. If it is omitted, the backend derives `/reset-password` from `Email__VerificationBaseUrl`; the request `Host` header is never used to create production reset links. The API always returns the same message whether or not an account exists. Configure SMTP in production so the user receives the link; development writes it to the backend log.

The SQL Server migrations add email-verification and password-reset fields to `Users`. Password reset stores only a SHA-256 token hash, and completes with a conditional one-time update. The reader font preference already has its own migration on this branch. Existing rows stay verified by default. When `Database__Provider=SqlServer`, application startup calls Entity Framework Core `MigrateAsync()` and can apply all SQL Server migrations pending in `__EFMigrationsHistory`. Review every pending migration and the target database history before deploying. See `RELEASE_CONFIGURATION.md` for the inspected database state and release checks.

The Swift app uses `POST /api/auth/register`, `POST /api/auth/login`, `POST /api/auth/resend-verification`, and `GET /api/me`. Email confirmation uses the link’s `GET /api/auth/verify-email` page followed by its form `POST`. Reader font persistence uses `PUT /api/readers/me/preferences`.

## Azure App Service book files

Set `BookContent__StoragePath` only if you want to override the default. In Development, PDFs are stored under `App_Data/book-content`. In an App Service deployment, the default is `HOME/data/book-content`, which keeps uploads out of the deploy package directory.
