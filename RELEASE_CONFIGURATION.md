# CellarS feature activation

The account recovery, Google sign-in, and Azure SQL changes are implemented in the application. These settings must be supplied by the deployment owner before those flows work in production. Keep credentials in Azure App Service Configuration or Key Vault; do not commit them to `appsettings.json`.

## Google sign-in

Create a Google OAuth client for the iOS app in Google Cloud Console. Register the callback URI using the reversed iOS client ID followed by `:/oauth2redirect`. Set the resulting values in both iOS build configurations:

- `GOOGLE_IOS_CLIENT_ID`: the iOS OAuth client ID.
- `GOOGLE_REVERSED_CLIENT_ID`: the reversed client ID used as the URL callback scheme.

The app reads these as `GoogleOAuthClientID` and `GoogleOAuthCallbackScheme` from its Info.plist. Configure the API's `Authentication:Google:ClientIds` setting with the accepted Google client ID audience(s), comma separated. Include the iOS client ID used by the app. The API validates Google's signature, issuer, audience, expiry, email verification, and the OAuth nonce.

## Account recovery email

Configure these App Service settings before enabling account recovery:

- `Email__Smtp__Host`
- `Email__Smtp__Port` (normally 587)
- `Email__Smtp__EnableSsl` (`true`)
- `Email__Smtp__Username` and `Email__Smtp__Password` when required by the provider
- `Email__From`
- `Email__PasswordResetBaseUrl` (the full `https://<host>/api/auth/reset-password` endpoint)
- `Email__VerificationBaseUrl` (the full `https://<host>/api/auth/verify-email` endpoint)

The `__` separators map to the nested .NET configuration keys. Use a mail provider credential or app password, not a personal mailbox password. The reset endpoint intentionally gives the same response for known and unknown addresses; verify mail delivery using a controlled account after configuration.

## Azure SQL password reset columns

The account recovery flow stores a token hash and an expiry time in the Users table. The cellarsreaderapp database had both columns and the 20261124085133_AddSqlServerPasswordResetTokens history entry on November 28, 2026.

## Deployment checks

1. Review the pending OptimizeUserEmailLookup migration before deployment. It normalizes email addresses, limits them to 320 characters and creates a unique index. Check for overlength addresses and collisions after normalization before applying it.
2. Configure SMTP and Google settings without exposing their values in source control or logs.
3. Deploy the API and iOS build with the same Google client configuration.
4. Verify password reset delivery and completion, Google sign-in for an existing and new reader, and account logout/re-login.
5. Verify offline access on a device with a current loan, then verify expiration and return revoke cached access.

These activation steps require production credentials and access. Local source changes alone do not change Azure App Service settings, the Azure SQL schema, or the installed iOS app.
