#!/usr/bin/env bash
# Crea la cartella da copiare sulla chiavetta: un solo exe con dentro tutto.
#
#   scripts/pubblica.sh            -> publish/Bollette-win-x64/   (PC di papà, Windows 64 bit)
#   scripts/pubblica.sh win-x86    -> per Windows a 32 bit
#   scripts/pubblica.sh linux-x64  -> per provare il pacchetto finale su Linux
set -euo pipefail

rid="${1:-win-x64}"
radice="$(cd "$(dirname "$0")/.." && pwd)"
uscita="$radice/publish/Bollette-$rid"

rm -rf "$uscita"

dotnet publish "$radice/src/PiattaformaP/PiattaformaP.csproj" \
    -c Release \
    -r "$rid" \
    -o "$uscita" \
    --nologo

# Con IncludeAllContentForSelfExtract tutto finisce nell'exe: qui resta solo quello
# che serve a chi lo installa.
find "$uscita" -mindepth 1 ! -name 'Bollette' ! -name 'Bollette.exe' -exec rm -rf {} +
cp "$radice/distribuzione/LEGGIMI.txt" "$uscita/"

echo
echo "Pronto: $uscita"
ls -lh "$uscita"
