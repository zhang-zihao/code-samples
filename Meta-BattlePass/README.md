# Meta – Battle Pass
Client-side battle pass orchestration, scheduling, and UI glue.

## Highlights
- Manages timers for current/future passes, subscribes to flow events, and coordinates refresh/claim/purchase calls.
- Calculates XP/reward unlocks and guards against stale content via selectors.
- Fires analytics (DNA/progression) and protects UX with timeout/timer safety.
- UI helper drives panel activation, claim-all, premium purchase entry, hover/select states, and badge refresh.

## Key files
- BattlePassService.cs — lifecycle/timer management, server calls (claim, refresh, purchase), reward logic, and tracking events.
- UIBattlePassHelper.cs — battle pass panel behavior, claim-all logic, hover timers, selection states, and button handlers.

## Skills demonstrated
LiveOps feature ownership, async service orchestration, timer-driven flows, analytics integration, and UI/controller coordination.
