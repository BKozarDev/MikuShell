cd /e/MacShell/Project; : > tests/st/go.txt; sh tests/st/go4.sh > tests/st/go.txt; cat tests/st/go.txt; grep -q idle tests/st/go.txt && bash tests/st/$1.sh 2>&1
