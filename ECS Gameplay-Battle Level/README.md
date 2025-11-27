# ECS Gameplay – Battle Level
Gameplay ECS systems driving battle-level XP/tier logic and event propagation for UI/network.

## Highlights
- On kill events, increments XP, recomputes tier from content settings, and multicasts net events to interested actors.
- Updates kills/deaths/score and combat tracking with content-driven rules and post-kill bonuses.
- Adapts ECS event components into simulation/UI-friendly events for client presentation.

## Key files
- CharacterXPSystem.cs — XP/tier calculation per kill, emits BattleLevel net events with serialized payloads.
- PlayerStatSystem.cs — kill/death bookkeeping, score adjustments, and combat tracking hooks from room settings.
- BattleLevelAdapter.cs — bridges ECS event data to simulation events for UI.

## Skills demonstrated
Deterministic ECS iteration, server-authoritative stat updates, content-driven tuning, network event serialization, and clean separation of sim vs. presentation.
