# KeelCompare

- KeelCompare is public. [GitHub Actions](.github/workflows/ci.yml) runs on pull requests and pushes to `main`. Check the run for the commit you pushed. If the repository becomes private, keep Actions disabled unless the owner explicitly authorizes remote CI.
- Run relevant tests locally before pushing. Use `dotnet test KeelCompare.slnx -c Release` on Windows or `dotnet test tests/KeelCompare.Tests -c Release` for the portable suite. See [Contributing](CONTRIBUTING.md#run-tests) for coverage and CI details.
- Keep the comparison engine and application layer portable. Restrict WPF and Windows APIs to the Windows project.
- Add tests with each behavior change. Keep fixtures synthetic and local.
- Keep real documents, draft files and personal paths out of public logs, screenshots and issues. Follow [SECURITY.md](SECURITY.md) for suspected vulnerabilities.
