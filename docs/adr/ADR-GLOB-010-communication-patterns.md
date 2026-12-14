# Communication patterns for the game platform

The platform uses Traefik as its only public entry point, SignalR/WebSocket for gameplay, HTTPS/REST for non-gameplay frontend operations, gRPC with Protocol Buffers for immediate service-to-service calls, and RabbitMQ with versioned Protocol Buffers contracts for idempotent asynchronous business events.

Dungeon uses an authenticated Redis backplane in production because its SignalR Hub runs on multiple replicas. The backplane distributes Hub messages between pods; it does not own gameplay state and does not require persistent Redis storage. Local and test environments may omit Redis when they run a single API instance.
