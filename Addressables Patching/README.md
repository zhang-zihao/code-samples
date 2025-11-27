# Addressables Patching
Production-ready live content/patching layer built on Unity Addressables and a custom LiveContent stack.

## Highlights
- Bootstraps content pipeline with encryption, command-line overrides, and startup CDN/catalog checks, exposing events for UI and telemetry.
- Supports lightweight updates and defensive re-initialization when Addressables catalogs fail; caches view collections and manages lifetime for HD/mobile variants.
- Handles catalog detection, user-confirmed/forced downloads, preloading startup bundles, and game flow locks/restart hooks.

## Key files
- ContentManagerService.cs — orchestrates content availability, events, encryption keys, dynamic config callbacks, and view lifetime tracking.
- LiveContentService.cs — extends base updater with Addressables catalog checks, lightweight update mode, cache cleanup, and view loading/caching.
- CDNDownloadService.cs — detects catalog updates, sizes downloads, drives progress, and triggers preload/restart flows.
- HotReloadService.cs, CDNDownloadPanel.cs, CDNDownloadRule.cs, ContentDownloadSetup.cs — UI/simulation glue for prompts and hot-reload triggers.

## Skills demonstrated
Unity Addressables/CDN patching, async workflows with progress reporting, dependency injection, resilient initialization/fallbacks, telemetry-friendly eventing, and asset lifetime management.
