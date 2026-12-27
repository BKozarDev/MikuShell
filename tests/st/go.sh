# ready: away for 4 minutes with no full-screen program in front, or for 15 minutes in any case
cd /e/MacShell/Project; for i in $(seq 1 1000); do t=$(powershell -NoProfile -ExecutionPolicy Bypass -File tests/idle.ps1 | tr -d '\r'); [ "$t" -gt 900 ] && { echo "idle $t"; exit; }
[ "$t" -gt 240 ] && ! powershell -NoProfile -ExecutionPolicy Bypass -File tests/toast/w.ps1 | grep -q '^front dota2' && { echo "idle $t, no game"; exit; }; sleep 25; done; echo "user is active"
