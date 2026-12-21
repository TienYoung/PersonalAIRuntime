# Repository conventions

- Use English for source code, identifiers, comments, UI strings, documentation, and file and directory names. Keep Chinese characters out of tracked files and paths.
- Write commit subjects, commit bodies, and annotated tag messages in English.
- Preserve Chinese speech recognition and Unicode input and output.
- Keep changes focused. Add shared abstractions only when a second concrete use case needs them. Keep documentation current and leave history in Git.
- Before implementing a feature with meaningful cross-component impact, explain its cost and tradeoffs to the user: affected components and interfaces, required client or device changes, architectural coupling, maintenance burden, risks, and expected benefit. Distinguish an approximation from the requested behavior (for example, request activity is not live speech). Recommend the smallest viable option and get the user's decision before materially expanding scope; do not silently trade architectural simplicity for feature completeness.
- Keep credentials, recordings, and machine-specific configuration out of Git.
- Use generic examples in source, tests, and documentation. Check staged changes and Git author, committer, and tagger identities for personal information before publishing.
