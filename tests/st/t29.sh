cd /e/MacShell/Project; I=tests/st/in.exe; O=tests/st/c; mkdir -p $O; V=${1:-old}
for t in "MT SA low:300" "MT B low:700" "MT SC low:500" "MT D low:900"; do tests/gap/w.exe "${t%%:*}" ${t##*:} & sleep 0.6; done; sleep 1
fin(){ powershell -NoProfile -Command "Get-Process w -EA 0 | ? { \$_.Path -like '*MacShell\Project*' } | Stop-Process"; }; trap fin EXIT
crop(){ $I move,1280,700 wait,200 shot,$O/$V-$1-tl.png,0,28,32,32,8 shot,$O/$V-$1-tm.png,1264,28,32,32,8 shot,$O/$V-$1-bm.png,1264,1332,32,32,8 shot,$O/$V-$1-br.png,2532,1332,32,32,8 shot,$O/$V-$1-mid.png,1264,678,32,32,8; tests/st/wl.exe | grep "^w "; }
$I act,"MT SA low" wait,300 safe key,91,37 wait,900 key,27 wait,300 act,"MT B low" wait,300 safe key,91,39 wait,900 key,27 wait,500
echo "== halves"; crop halves
$I act,"MT SA low" wait,300 safe key,91,38 wait,900 key,27 wait,200 act,"MT B low" wait,300 safe key,91,38 wait,900 key,27 wait,200 act,"MT SC low" wait,300 safe key,91,37 wait,700 key,91,40 wait,900 key,27 wait,200 act,"MT D low" wait,300 safe key,91,39 wait,700 key,91,40 wait,900 key,27 wait,500
echo "== quarters"; crop quarters
$I act,"MT SA low" wait,300 safe key,91,38 wait,700 key,91,38 wait,700; echo "== after more"; crop more
