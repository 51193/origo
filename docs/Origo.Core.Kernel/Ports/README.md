# Ports

> [↑ Back to Origo.Core.Kernel](../README.md)

Internal kernel-shell port namespace. Ports construct and bind runtime/context objects for shell callers, remain invisible to consumer compilation, and are exposed to shell assemblies only through `InternalsVisibleTo`.

## Port Contract

| Port | Reason | Removal condition |
|------|--------|-------------------|
| `HostKernelPort` | The Core shell facade must construct the concrete runtime/SND context while the kernel assembly stays internal inside the package; when a file system is supplied it persists the system blackboard at `SaveRootPath/system.json`. | Remove when the shell can construct an equivalent host through stable contracts, or when composition moves to a shared host package. |
| `AdapterHostKernelPort` | The Godot adapter shell must construct its runtime, observer topology, and SND context for real Godot `Node` scene hosts without duplicating Core startup orchestration. | Remove when a scene host can construct runtime/context entirely through stable contracts without an adapter-specific port. |

---
[↑ Back to Origo.Core.Kernel](../README.md)
