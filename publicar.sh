#!/usr/bin/env bash
# Gera o pacote completo do RevisorFRX para Windows, pronto para colar na pasta da empresa:
#
#   publish/RevisorFRX/            ← pasta pronta (RevisorFRX.exe + Preview\)
#   publish/RevisorFRX-<data>.zip  ← a mesma pasta compactada
#
# Uso:
#   ./publicar.sh                         # DLLs do FastReport em lib/FastReport/
#   ./publicar.sh "/caminho/das/dlls/"    # DLLs em outra pasta
#
# Sem as DLLs do FastReport, o pacote sai sem o preview (botão 👁 avisa que falta o módulo).
set -euo pipefail

RAIZ="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
FASTREPORT_DIR="${1:-$RAIZ/lib/FastReport/}"
[[ "$FASTREPORT_DIR" == */ ]] || FASTREPORT_DIR="$FASTREPORT_DIR/"

SAIDA="$RAIZ/publish/RevisorFRX"
ZIP="$RAIZ/publish/RevisorFRX-$(date +%Y-%m-%d).zip"

echo "==> Limpando $SAIDA"
rm -rf -- "${SAIDA:?}"
mkdir -p "$SAIDA"

echo "==> Publicando RevisorFRX (win-x64, arquivo único)"
dotnet publish "$RAIZ/RevisorFRX.App" -c Release -r win-x64 --self-contained true \
  -p:PublishSingleFile=true -p:DebugType=none -o "$SAIDA" -v q

if [[ -f "${FASTREPORT_DIR}FastReport.dll" ]]; then
  echo "==> Compilando o Preview (DLLs em $FASTREPORT_DIR)"
  dotnet build "$RAIZ/RevisorFRX.Preview" -c Release -p:DebugType=none \
    -p:FastReportDir="$FASTREPORT_DIR" -o "$SAIDA/Preview" -v q
else
  echo "!!  FastReport.dll não encontrada em $FASTREPORT_DIR — pacote SEM o preview (👁)."
fi

echo "==> Compactando"
rm -f -- "${ZIP:?}"
(cd "$RAIZ/publish" && zip -qr "$ZIP" RevisorFRX)

echo
echo "Pronto:"
echo "  Pasta: $SAIDA"
echo "  Zip:   $ZIP ($(du -h "$ZIP" | cut -f1))"
echo
echo "No Windows: descompacte e abra RevisorFRX\\RevisorFRX.exe."
echo "O zip contém as DLLs comerciais do FastReport — distribua só dentro da empresa."
