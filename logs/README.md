# Logs

Runtime logs written by the web application land here. The folder is tracked so every teammate has the same layout, but its contents are ignored by Git.

- **`cciscovery-YYYYMMDD.log`**: daily rolling application log written by Serilog. The last 14 files are kept.
- **Where it is resolved from**: the app writes to this repository-level `logs/` folder when it is started from the source tree, and to `<content root>/logs` otherwise. Set `Logging:FileDirectory` in `appsettings.Local.json` to override it.
- **Tests**: the integration test host sets `Logging:DisableFileSink=true`, so running `dotnet test` never creates files here.

When you report a bug, attach the relevant lines from the newest log file and redact any email address or student number first.
