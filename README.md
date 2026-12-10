# CisBox

Cross-platform desktop application written in **C# (.NET 9)** and **Avalonia UI** for offline deployment, configuration, and auditing of Cisco IOS / IOS XE routers and switches over **RS-232/UART** console cables and **SSH v2**.

![CisBox UI Overview](docs/cisbox_ui_overview.png)

## Why I built this

Pasting large Cisco configs into PuTTY or Minicom over a 9600-baud serial console often drops characters due to UART FIFO buffer overruns, while tools like Ansible or Netmiko assume working IP/SSH connectivity and a Python runtime. CisBox is a standalone Windows/Linux desktop binary built for Day-0 offline provisioning and fast site administration — cutting typical 2-node setup time from **~25 minutes manually down to ~3.5 minutes (7.3x faster)** with **0% dropped commands**.

## Key Features

- **Unified Async Transport (`IConnectionService`)** — works seamlessly over Serial RS-232/USB-UART (with auto-baud detection `9600–115200`) and SSH v2 (password and RSA/Ed25519 keys) via `SSH.NET`.
- **Deterministic FSM Line-by-Line Deployer** — waits for the Cisco IOS prompt after each command with adaptive timeouts per command class, handles initial boot dialogs automatically, and stops immediately on CLI syntax errors.
- **Parametrized Config Generator** — generates Day-0 setups, VLANs, 802.1Q trunks, DHCP pools, NAT/PAT, SSHv2 hardening, and L2 protections (PortFast, BPDU Guard, DHCP Snooping).
- **Built-in Tools** — embedded RFC 1350 TFTP server, SCP file manager, CDP neighbor discovery, configuration audit, CSV batch provisioning, and an integrated live terminal with a 100k-char ring buffer and ANSI filtering.
- **Cross-Platform** — Avalonia UI 11 (MVVM via `CommunityToolkit.Mvvm`), self-contained builds for Windows x64 and Linux x64.

## Project Structure

```text
src/CiscoConfigDeployer/
├── Models/          # Domain models (VLAN, DHCP, NAT, SSH sessions, presets)
├── Services/        # FSM deployer, Serial/SSH transports, TFTP server, SCP, CDP, Audit
├── ViewModels/      # MVVM ViewModels (Terminal, Provisioning, SSH Hub, Bulk Runner)
└── Views/           # Avalonia XAML views
tests/CiscoConfigDeployer.Tests/
└── Program.cs       # Automated unit & integration test suite
```

## Build & Run

Requires **.NET 9 SDK**.

```bash
# Run the desktop app
dotnet run --project src/CiscoConfigDeployer/CiscoConfigDeployer.csproj

# Run tests
dotnet run --project tests/CiscoConfigDeployer.Tests/CiscoConfigDeployer.Tests.csproj
```

## License

MIT
