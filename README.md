# Origo

Origo is a deterministic, persistence-first, engine-agnostic C# game runtime
kernel. Describe game state, scenes, and stateless strategies behind stable
contracts, and let Origo own frame orchestration, entity lifecycle, sessions,
and transactional save/load.

## Goal

Developers and AI agents should not need to rebuild entity containers,
lifecycle ordering, scene startup, multi-session orchestration, headless
verification, or atomic save/load plumbing for every game. Game code defines
strategies, scenes, and data; Origo provides the deterministic frame loop,
entity lifecycle, foreground/background sessions, strict persistence, remote
console observability, and engine adapter boundary.

The framework keeps those responsibilities behind stable public contracts so
gameplay logic can be built, tested headlessly, and driven by tools or agents
independently of presentation wiring.

## Documentation

- [Manual](https://github.com/51193/origo/blob/main/docs/README.md) — audience paths, module index, and documentation rules.
- [Capabilities](https://github.com/51193/origo/blob/main/docs/usage/capabilities.md) — what the framework provides.
- [Architecture](https://github.com/51193/origo/blob/main/docs/architecture/overview.md) — runtime and layer design.
- [Agent workflow](https://github.com/51193/origo/blob/main/AGENTS.md) — repository development rules for agents.
- [Contributing](https://github.com/51193/origo/blob/main/CONTRIBUTING.md) — development setup and contribution loop.

## License

MIT. See [LICENSE](https://github.com/51193/origo/blob/main/LICENSE).
