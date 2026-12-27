S="powershell -NoProfile -ExecutionPolicy Bypass -File tests/toast/send.ps1"
(sleep 1.5; $S full) & tests/toast/dump.exe stay 700 > tests/toast/1.txt 2>&1; wait
(sleep 1.5; $S full) & tests/toast/dump.exe away 700 "Понятно" > tests/toast/2.txt 2>&1; wait
(sleep 1.5; $S 2) & tests/toast/dump.exe away 100 > tests/toast/3.txt 2>&1; wait
$S clear
