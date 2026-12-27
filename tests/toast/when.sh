# waits until the user is away, then runs the given command
cd /e/MacShell/Project; for i in $(seq 1 ${MAXI:-170}); do t=$(powershell -NoProfile -ExecutionPolicy Bypass -File tests/idle.ps1 | tr -d '\r'); [ "$t" -gt 240 ] && { echo "idle $t"; sh "$1"; exit; }; sleep 20; done; echo "user is active"
