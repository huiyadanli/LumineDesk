# Project Guidelines

- Write all Git commit messages in English, including the subject and body.
- Save C# files as UTF-8 without a BOM.
- Follow [docs/design/overview.md](docs/design/overview.md) as the authoritative design reference. Update it before changing the architecture layers, threading model, or behavior that affects parity with the original Lumine2 client.

## Architecture

| Project | Allowed dependencies | Restrictions |
|---|---|---|
| `LumineDesk.Core` (net10.0) | BCL, `Microsoft.Extensions.Logging.Abstractions` | No references to other projects, Win32, or WPF. No file or network I/O. |
| `LumineDesk.Infrastructure` (net10.0) | Core | No references to Platform or App. No Win32 calls. |
| `LumineDesk.Platform.Windows` | Core, native libraries | No references to Infrastructure or App. No business decisions. |
| `LumineDesk.App` | All of the above | ViewModels must not call Win32 or make HTTP requests directly. |

- Define interfaces for external capabilities in `Core/Ports`. Implement them in Infrastructure or Platform and register them only in the App composition root.
- Do not use a static singleton for the current environment. Have `AgentSession` create runtime objects and pass them through constructors.
- Keep `Dispatcher` calls out of the screen capture, inference, and action execution hot paths. The UI pulls immutable snapshots.

## Coding Standards

- Add comments to every new class, property, field, and method. Explain the core logic and execution steps.
- Generally, keep one class per file. Enums and small, single-purpose types may share a file.
- Mark nullable types with `?`. Use `_camelCase` for private fields and `PascalCase` for public members.
- Use only `System.Text.Json` for JSON processing.

## Building and Testing

The Linux environment lacks the .NET SDK. From Linux, run builds and tests on Windows via `winhost`.

```powershell
ssh winhost 'cd E:\HuiPrograming\game-agent-open\LumineDesk; dotnet test LumineDesk.slnx -nologo -tl:off'
```
