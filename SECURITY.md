# Security and privacy

Ultimate AI is a Windows prototype. Local execution isn't a substitute for review: model outputs can be wrong, external models and binaries carry supply-chain risks, and browser actions still use the network.

## Reporting a concern

Use this repository's **Security → Report a vulnerability** option if private vulnerability reporting is enabled. If it is unavailable, open a public issue asking for a private reporting channel, without including sensitive details or instructions for abuse. Do not attach real screen captures, chats, credentials, personal paths, or private documents.

A useful report identifies the affected commit or release, the Windows and engine versions, the expected security boundary, and the observed impact using synthetic data. Reports are best-effort; do not assume there is a formal remediation deadline.

## Using Partner safely

- Screen capture is off until explicitly started. The lit U indicates an active session; collapsing the bar does not pause it. Stop before opening sensitive information.
- Review click and write confirmations. Grant access only to the project folder needed for the current task; begin with a disposable workspace if evaluating changes.
- Download runtimes and weights from trusted upstream sources and review exact version, file integrity and terms. Don't use unknown custom checkpoints or unsigned binaries merely because their names look familiar.
- Don't publish your app data directory or live backup configuration. It can contain chats, image history, workspace details and project paths. Share synthetic reproductions instead.