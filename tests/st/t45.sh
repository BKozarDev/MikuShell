cd /e/MacShell/Project; st(){ powershell -NoProfile -ExecutionPolicy Bypass -File tests/st/do.ps1 "$1"; }; I=tests/st/in.exe
../Program/MacShell.exe --quit; sleep 2
restore(){ $I up ku,91; build/all/MacShell.exe --quit; sleep 2; rm -f build/all/settings.json build/all/settings.json.bak build/all/tray.txt build/all/discord.dat; explorer.exe 'E:\MacShell\Program\MacShell.exe'; echo restored; }; trap restore EXIT
sed 's/"hide": false/"hide": true/; s/"cursors": true/"cursors": false/; s/"wins": true/"wins": false/; s/"stage": true/"stage": false/' app/settings.json > build/all/settings.json; grep -q '"menu"' build/all/settings.json || sed -i '1s/$/\n  "menu": true,/' build/all/settings.json
build/all/MacShell.exe & sleep 14
C=$(st bars | grep chevron | head -1 | grep -o "[0-9]*,[0-9]*$")
echo "== Dock comes"; st dk; $I move,1280,1200 wait,900 move,1280,1439 wait,1200; for i in 1 2 3; do st dk; done; P=$(st tgw | grep -o "at [0-9]*,[0-9]*" | cut -c4-); echo "island $P"; [ "${P#*,}" -lt 1440 ] || exit; $I glide,1280,1439,$P click,$P wait,1800 front; st tgw; st dk
echo "== mouse far up for 3 s"; $I glide,$P,1280,300 wait,3000; st tgw; st "st dock"
echo "== mouse over the chats, then up again"; $I move,$P wait,500 move,1280,300 wait,1500; st tgw
echo "== another window in front"; tests/gap/w.exe "MT B low" 700 & sleep 1.5; $I act,"MT B low" wait,1500 front; st tgw; st dk; powershell -NoProfile -Command "Get-Process w | ? { \$_.Path -like '*MacShell\Project*' } | Stop-Process"
echo "== log"; grep -v "tray:" build/all/macshell.log | tail -6 | cut -c1-250
