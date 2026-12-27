# Tasks

## 1. Conditional integrity check

- [x] 1.1 Run the check only after an unclean stop or when no check passed in the last 7 days; verify with `IntegrityCheckShould`
- [x] 1.2 Enter recovery mode when a skipped check meets an unreadable file, and check again until a check passes; verify with `IntegrityCheckShould`
- [x] 1.3 Verify with the real daemon and the fake provider: first start, start after a clean stop, start after a kill
