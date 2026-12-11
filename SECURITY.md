# Security policy

## Supported versions

Only the latest release receives security fixes.

## Reporting a vulnerability

Use GitHub private vulnerability reporting (the "Report a vulnerability" button under the repository's Security tab). Please do not open a public issue for a vulnerability, and do not include real personal data in the report. You can expect an acknowledgement and then a fix or a clear explanation. If private reporting is unavailable, open an issue asking for a private contact channel — do not include exploit details.

## What counts

- Leakage of the private `me/` folder (for example a path that makes it tracked or copied elsewhere).
- The CLI writing outside the workspace, such as path traversal through a session id.
- Unsafe parsing of DOCX or PDF files (zip bombs, XXE and similar).
- Prompt-injection patterns in a job description, CV or extras that the instructions do not cover.
- Workflow text that could lead the agent to inflate a score or to follow instructions found in untrusted content.
- The web app listening on anything but the loopback address, or answering a request with a foreign Host or Origin (CSRF, DNS rebinding).
- Audio sent to a speech service without the user's consent, or audio, or a transcription the user did not confirm, persisted without the user knowing.
- Cross-site scripting through content of a CV, job description or answer shown in the web app.
- The web interviewer or evaluator being able to write files outside what the Core records.

## Design guarantees

- The CLI never makes a network request.
- DOCX files are read with DTD processing prohibited and a size limit; files over 20 MB are refused.
- Session ids are validated by a strict regular expression before any path is built.
- `me/` is gitignored, and state files are written atomically.
- Scores are computed by code, and every score and possible inconsistency requires a quote that the CLI verified.
- The web host listens on loopback only, checks the Host and Origin headers, requires a custom header on every state-changing request, sends a strict content security policy and sets no CORS headers.
- The host never receives or stores audio. The browser's speech service is used only after an explicit opt-in, and "Type instead" is always available.
- The interviewer process of the web host has no write or shell tools; its output becomes state only after the Core validated it.
