# DRM hardening and demo runbook

## Current protections

- The API checks the user's role, the book's approved status and documented rights, plus an active reader loan or student class assignment before returning a PDF.
- API responses use `private, no-store`; the app refreshes access online before opening a cached copy when possible.
- Offline copies are AES-GCM encrypted, with the encryption key stored in device-only Keychain storage.
- The app uses server time and a monotonic clock for loan expiry. It fails closed after a reboot or an invalid clock change until it can resynchronize.
- The app puts a reader watermark over the PDF and removes the temporary readable file when the reader closes.

These controls raise the effort required to copy a book. They cannot stop screenshots, a modified device, or someone extracting content while it is displayed.

## Demo preparation

1. Choose a public-domain or suitably open-licensed PDF that the project is allowed to redistribute under its lending model.
2. Create or select its book record with the correct rights type, license name where required, and an HTTPS rights evidence URL.
3. Upload the reader-ready PDF as the publisher account that owns that record.
4. Have an administrator review and approve the rights declaration. The record must show `Approved` and the PDF must exist in configured storage.
5. Sign in to the app as a Reader, borrow the title while online, and open it once. Keep the loan active for the demo.
6. To demonstrate offline reading, use “Save Offline” while connected, then disconnect and reopen the book before the loan expiry. Do not reboot the device before the offline portion; the app intentionally requires a fresh online time sync after reboot.
7. Close the reader to demonstrate that the temporary readable file is removed. Reopening from the encrypted cache requires a valid loan and trusted time.

For a Student demo, assign the approved book to a class and enroll the student account. The current implementation requires the Student to be online to verify the class assignment; use a Reader loan for the offline portion of the demo.

## Local hardening changes

- Trusted clock anchors and offline loan expiry records use device-only Keychain entries instead of `UserDefaults`.
- The encrypted cache key and files are available only while the device is unlocked.
- The app closes the reader when it enters the background so the existing sheet-dismiss cleanup removes the readable copy. Returning to the app requires reopening the book.
- Crash leftovers in the app's designated reading folders are removed the next time the app starts.
- Loan renewal is applied as a conditional database update, so two concurrent renewal requests cannot both extend the same loan.

## Remaining limits

This remains application-level DRM for a PDF reader, not tamper-proof DRM. A stronger commercial DRM system would require a supported protected-content format/player and licensing service. Avoid promising that the app prevents screenshots or copying on a compromised device.

This runbook does not identify or upload a specific demo title. Confirm the book's redistribution rights and storage configuration before using it in a presentation.
