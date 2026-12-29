#!/usr/bin/env bash
# Return the merge tree ID without changing HEAD, the index or the working tree.
set -euo pipefail
tip=$(git rev-parse --verify --end-of-options "${1:?Expected upstream commit}^{commit}")
if ! tree=$(git merge-tree --write-tree --name-only --no-messages HEAD "$tip"); then
  echo '::error::Git не смог объединить изменения. Проверьте список конфликтов и разрешите их вручную.' >&2
  printf '%s\n' "$tree" | sed 's/^/  > /' >&2
  exit 1
fi

# A change of workflow, build/test policy or publisher identity needs review.
protected=(
  .github/workflows .github/actions .gitmodules .gitattributes
  build.ps1 engine/build.ps1 engine/host tools/web tools/package-wallpapers.ps1 tools/package-piapro.ps1
  tests/frames tests/score integrations/mikushell-sing tests/engine tests/play tests/catalog tests/miku wallpapers/check.ps1 release.ps1 tools/sync-upstream.sh tools/test-miku.ps1
  tools/sign-update.ps1 src/update-key.pub assets/miku-update.pub
)
paths=()
for file in "${protected[@]}"; do paths+=(":(icase)$file"); done
changed=$(git diff --no-renames --name-only HEAD "$tree" -- "${paths[@]}")
if [[ -n "$changed" ]]; then
  echo '::error::Изменения в защищённых файлах требуют ручной проверки.' >&2
  printf '%s\n' "$changed" | sed 's/^/  > /' >&2
  exit 1
fi
printf '%s\n' "$tree"
