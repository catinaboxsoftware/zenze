#!/usr/bin/env bash
# Verifica che le istruzioni di installazione del README funzionino con i pacchetti costruiti da questo repository:
# installa il tool Zenze.Tool da un feed locale, genera il codice di un database SQLite di prova, e compila ed esegue
# un'app che usa Zenze.Providers.Sqlite.MicrosoftDataSqlite e Zenze.Orm con quel codice.
#
# Uso: check-readme.sh <cartella dei .nupkg> <versione dei pacchetti>
set -euo pipefail

feed="$(cd "$1" && pwd)"
version="$2"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

# uso una cache dei pacchetti solo mia, così non vengono usati pacchetti Zenze di un'esecuzione precedente della stessa versione
export NUGET_PACKAGES="$work/packages"

# i pacchetti Zenze.* vengono solo dal feed locale, anche se la stessa versione è già su nuget.org, e il resto da nuget.org
cat > "$work/nuget.config" <<NUGET
<configuration>
  <packageSources>
    <clear />
    <add key="local" value="$feed" />
    <add key="nuget" value="https://api.nuget.org/v3/index.json" />
  </packageSources>
  <packageSourceMapping>
    <packageSource key="local">
      <package pattern="Zenze.*" />
    </packageSource>
    <packageSource key="nuget">
      <package pattern="*" />
    </packageSource>
  </packageSourceMapping>
</configuration>
NUGET

# installo il tool dal feed locale in una cartella di lavoro, senza toccare quelli dell'utente
dotnet tool install Zenze.Tool --tool-path "$work/tool" --configfile "$work/nuget.config" --version "$version"
"$work/tool/zenze" scaffold --help > /dev/null

# creo un database SQLite con due tabelle e genero il codice come dice il README
python3 - "$work/shop.db" <<'PY'
import sqlite3, sys
connection = sqlite3.connect(sys.argv[1])
connection.executescript("""
CREATE TABLE users (id INTEGER PRIMARY KEY AUTOINCREMENT, name TEXT NOT NULL, created_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP);
CREATE TABLE orders (id INTEGER PRIMARY KEY AUTOINCREMENT, user_id INTEGER NOT NULL, total NUMERIC NOT NULL);
""")
connection.commit()
PY
mkdir "$work/app"
ZENZE_CONNECTION="Data Source=$work/shop.db" "$work/tool/zenze" scaffold --provider sqlite --output "$work/app/Data" --namespace Shop.Data --singularize

# un'app che usa i pacchetti dal feed locale, con la stessa configurazione
cat > "$work/app/app.csproj" <<CSPROJ
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>disable</ImplicitUsings>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Zenze.Providers.Sqlite.MicrosoftDataSqlite" Version="$version" />
    <PackageReference Include="Zenze.Orm" Version="$version" />
  </ItemGroup>
</Project>
CSPROJ
cp "$work/nuget.config" "$work/app/nuget.config"
cat > "$work/app/Program.cs" <<'CS'
using System;
using System.Data.Common;
using Microsoft.Data.Sqlite;
using Shop.Data.Crudders;
using Shop.Data.Entities;
using Zenze.Orm;
using Zenze.Providers.Sqlite;
using Zenze.Queries.Sessions;

await using DbDataSource dataSource = SqliteFactory.Instance.CreateDataSource(args[0]);
await using QuerySession session = new(dataSource, SqliteDialect.Instance);
UserCrudder crudder = new CrudderFactory(session).Create<UserCrudder>();
User user = new() { Name = "anna" };
await crudder.InsertAsync(user);
User? read = await crudder.SelectByPrimaryKeyAsync(user.Id);
Console.WriteLine($"{read?.Id} {read?.Name}");
CS

# compilo ed eseguo l'app, e controllo che la riga scritta sia stata riletta
(cd "$work/app" && dotnet build --nologo -v quiet)
output="$(cd "$work/app" && dotnet run --no-build -- "Data Source=$work/shop.db")"
[[ "$output" == "1 anna" ]] || { echo "Risultato inatteso: '$output'" >&2; exit 1; }
echo "Le istruzioni del README funzionano con i pacchetti della versione $version"
