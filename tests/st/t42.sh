source <(sed -n '1,/^C()/p' tests/st/t38.sh | sed 's/^cd .*c; mkdir -p \$O$/&/')
sleep 3; for T in 1; do echo "== centre"; $I click,$(pos Centre) wait,900 shot,$O/centre.png,2180,0,380,640,1 key,27 wait,500
P=$(pos Centre 2); echo "second $P"; [ -n "$P" ] && $I click,$P wait,900 shot,$O/centre2.png,4100,0,380,640,1 key,27 wait,500
echo "== menu"; $I safe key,91 wait,900 shot,$O/menu.png,820,540,920,900,1; $I key,27 wait,500; st start; for i in 1 2 3; do $I safe key,91 wait,900 key,27 wait,500; done; st start
st "ui pad"; $I wait,1300 shot,$O/pad.png,700,300,900,500,1 key,27 wait,900; $I shot,$O/bar.png,1700,0,860,34,1; done
echo "== log"; grep -v "tray:" build/all/macshell.log | tail -3 | cut -c1-250
