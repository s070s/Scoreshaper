#!/usr/bin/env bash
# Installed by TailorAgents (tools/install-repo.mjs): the toolchain of this repo in a cloud session. Runs at every session
# start and is quick when the tools are there. Each step says what failed; the others still run. Exit 1 = a step failed.
set -u
failed=0

# Adds one export line for the shells of this session (Claude Code reads $CLAUDE_ENV_FILE after the hook).
persist() {
  if [ -n "${CLAUDE_ENV_FILE:-}" ]; then echo "export $1" >> "$CLAUDE_ENV_FILE"; fi
}

fail() {
  echo "$1"
  failed=1
}


# .NET SDK of global.json. Microsoft's installer needs builds.dotnet.microsoft.com; Ubuntu's package is the fallback and
# may be too old for global.json.
setup_dotnet() {
  local root=/usr/local/dotnet installer=/tmp/dotnet-install.sh channel
  if [ -x "$root/dotnet" ]; then export DOTNET_ROOT="$root" PATH="$root:$PATH"; fi
  if ! dotnet --version >/dev/null 2>&1; then
    local version=(--channel LTS)
    if [ -f global.json ]; then version=(--jsonfile global.json); fi
    if curl -fsSL --max-time 30 https://dot.net/v1/dotnet-install.sh -o "$installer" \
      && bash "$installer" "${version[@]}" --install-dir "$root" --no-path >/tmp/dotnet-install.log 2>&1; then
      export DOTNET_ROOT="$root" PATH="$root:$PATH"
    else
      channel=$(grep -oE '"version": *"[0-9]+\.[0-9]+' global.json 2>/dev/null | grep -oE '[0-9]+\.[0-9]+$')
      (apt-get update && apt-get install -y "dotnet-sdk-${channel:-10.0}") >/tmp/dotnet-apt.log 2>&1
    fi
  fi
  if ! dotnet --version >/dev/null 2>&1; then
    fail ".NET SDK missing or older than global.json asks: add builds.dotnet.microsoft.com and ci.dot.net to the allowed domains of this cloud environment."
    return
  fi
  if [ -n "${DOTNET_ROOT:-}" ]; then
    persist "DOTNET_ROOT=\"$DOTNET_ROOT\""
    persist "PATH=\"$DOTNET_ROOT:\$PATH\""
  fi
  persist 'DOTNET_CLI_TELEMETRY_OPTOUT=1'
  persist 'DOTNET_NOLOGO=1'
  export PATH="$HOME/.dotnet/tools:$PATH"
  persist 'PATH="$HOME/.dotnet/tools:$PATH"'
  if ! command -v roslynator >/dev/null 2>&1; then
    dotnet tool install -g roslynator.dotnet.cli >/tmp/roslynator.log 2>&1 || fail "roslynator not installed (log: /tmp/roslynator.log); dotnet format still works."
  fi
}
setup_dotnet

exit "$failed"
