# Mostra le ricette disponibili.
default:
    @just --list

# Imposta la versione comune per tutti i package Zenze: senza argomento incrementa l'ultimo numero.
set-version version='':
    #!/usr/bin/env bash
    set -euo pipefail
    version={{quote(version)}}
    current=$(sed -n 's|.*<Version>\([^<]*\)</Version>.*|\1|p' Directory.Build.props)
    if [[ -z "$version" ]]; then
      if [[ "$current" =~ ^([0-9]+\.[0-9]+\.[0-9]+)-(.+\.)([0-9]+)$ ]]; then
        version="${BASH_REMATCH[1]}-${BASH_REMATCH[2]}$((10#${BASH_REMATCH[3]} + 1))"
      elif [[ "$current" =~ ^([0-9]+)\.([0-9]+)\.([0-9]+)$ ]]; then
        version="${BASH_REMATCH[1]}.${BASH_REMATCH[2]}.$((10#${BASH_REMATCH[3]} + 1))"
      else
        echo "Incremento automatico non disponibile per ${current}; specificare la versione." >&2
        exit 1
      fi
    fi
    [[ "$version" =~ ^[0-9]+\.[0-9]+\.[0-9]+(-[0-9A-Za-z]+([.-][0-9A-Za-z]+)*)?$ ]] || {
      echo "Versione non valida: $version" >&2
      exit 1
    }
    sed -i.bak "s|<Version>[^<]*</Version>|<Version>$version</Version>|" Directory.Build.props
    rm Directory.Build.props.bak
    echo "Zenze version: $version"

# Crea gli archivi .nupkg di tutti i package in artifacts/, per controllarli prima di pubblicarli; la pubblicazione la fa la GitHub Action dai tag vX.Y.Z.
pack:
    rm -rf artifacts
    dotnet pack Zenze.slnx --configuration Release --output artifacts

# Verifica che i link e le ancore di README e docs/ risolvano e che inglese e italiano siano allineati.
check-docs:
    python3 scripts/check-docs.py

# Verifica che le istruzioni di installazione del README funzionino con i pacchetti: installa il tool, genera il codice di un SQLite di prova e compila un'app che usa le librerie.
check-readme: check-docs pack
    bash scripts/check-readme.sh artifacts "$(dotnet msbuild Directory.Build.props -getProperty:Version)"

# Esegue i test con la copertura delle righe e fallisce sotto la soglia (95% se non indicata).
coverage threshold='95':
    rm -rf coverage
    dotnet test tests/Zenze.Tests --collect:"XPlat Code Coverage" --results-directory coverage
    dotnet test tests/Zenze.IntegrationTests --collect:"XPlat Code Coverage" --results-directory coverage
    python3 scripts/check-coverage.py coverage {{threshold}}

# Compila la soluzione.
build:
    dotnet build Zenze.slnx

# Applica le regole di formattazione di .editorconfig.
format:
    dotnet format Zenze.slnx --severity warn

# Verifica che il codice rispetti le regole di formattazione di .editorconfig, senza modificarlo.
format-check:
    dotnet format Zenze.slnx --verify-no-changes --severity warn

# Esegue i test unitari, che non richiedono servizi esterni; filtro facoltativo nel formato di dotnet test (es. FullyQualifiedName~JoinTests).
test filter='':
    #!/usr/bin/env bash
    set -euo pipefail
    filter={{quote(filter)}}
    args=()
    if [[ -n "$filter" ]]; then
      args+=(--filter "$filter")
    fi
    dotnet test tests/Zenze.Tests ${args[@]+"${args[@]}"}

# Avvia Docker se non è già attivo e attende che risponda.
docker-up:
    #!/usr/bin/env bash
    set -euo pipefail
    if docker info >/dev/null 2>&1; then
      echo "Docker attivo"
      exit 0
    fi
    if [[ "$(uname)" == "Darwin" ]]; then
      open -a Docker
    else
      echo "Docker non è attivo: avviarlo e riprovare." >&2
      exit 1
    fi
    for _ in $(seq 1 60); do
      if docker info >/dev/null 2>&1; then
        echo "Docker attivo"
        exit 0
      fi
      sleep 2
    done
    echo "Docker non ha risposto entro 2 minuti." >&2
    exit 1

# Esegue i test di integrazione sui database in container (avvia Docker se serve; SQL Server su un Mac con Apple silicon richiede Rosetta in Docker Desktop); filtro facoltativo come per test.
test-integration filter='': docker-up
    #!/usr/bin/env bash
    set -euo pipefail
    filter={{quote(filter)}}
    args=()
    if [[ -n "$filter" ]]; then
      args+=(--filter "$filter")
    fi
    dotnet test tests/Zenze.IntegrationTests ${args[@]+"${args[@]}"}

# Esegue tutti i test, unitari e di integrazione, senza filtro: per filtrare usare test o test-integration.
test-all: test test-integration

# Genera entità, mappe e crudder dallo schema di un database, con le opzioni di zenze scaffold (es. just scaffold --output Data --namespace App.Data); la connessione si passa in ZENZE_CONNECTION.
[positional-arguments]
scaffold *args:
    @dotnet run --project src/Zenze.Cli -- scaffold "$@"
