powershell -NoProfile -ExecutionPolicy Bypass -File tests/all-src/mk.ps1 2>&1 | grep -v CS0649 | tee tests/st/b.txt; grep -q ^OK tests/st/b.txt
