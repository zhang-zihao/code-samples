# NFT / Limited Inventory
Lightweight cache for limited-time inventory items and remote asset fetching.

## Highlights
- Syncs limited inventory on auth and reconciles live player inventory to keep blocked/restored items accurate during a session.
- Downloads/caches remote textures and returns sprites with optional caching and null-safe flow.

## Key files
- LimitedInventoryService.cs — auth-driven cache init, event wiring, and live reconciliation against player inventory.
- UrlImageService.cs — async UnityWebRequest texture fetch with caching and sprite creation helpers.

## Skills demonstrated
Client-side caching, flow-event integration, defensive data reconciliation, async asset download, and lightweight resource reuse.
