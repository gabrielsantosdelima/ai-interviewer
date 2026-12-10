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

## Design guarantees

- The CLI never makes a network request.
- DOCX files are read with DTD processing prohibited and a size limit; files over 20 MB are refused.
- Session ids are validated by a strict regular expression before any path is built.
- `me/` is gitignored, and state files are written atomically.
- Scores are computed by code, and every score and possible inconsistency requires a quote that the CLI verified.
