# Sign-In Flow – Google Play
Platform-aware sign-in and account linking modules for Google Play.

## Highlights
- Sign-in task fetches metadata patch, derives device ID/token, attempts silent Google Play auth, and prepares link payloads.
- Modular link UI supports localized strings, enabled/disabled icons, analytics events, and robust error/UI feedback.
- Cancellation-aware async steps with profiling hooks for performance tracing.

## Key files
- UserSignInTask.cs — end-to-end sign-in/link flow with device token management and Google Play silent login.
- BasicLinkModule.cs — base link module abstraction for account linking UX/state.
- GooglePlayLinkModule.cs — Google Play implementation with localized strings, icon states, and async linking.

## Skills demonstrated
Platform auth/linking, DI-driven service access, cancellation-safe async flows, UX/telemetry integration, and defensive error handling.
