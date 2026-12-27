# perl ap.pl patchfile : blocks "@@ file" then <<<< old ==== new >>>> ; each old must match exactly once
use strict; my ($p)=@ARGV; local $/; open F,'<:raw',$p or die; my $t=<F>; close F; $t=~s/\r//g; my (%f,$cur,$bad); my $n=0;
while($t=~/\G\s*(?:@@ (\S+)\n|<<<<\n(.*?)\n?====\n(.*?)\n?>>>>\n)/gcs){ if(defined $1){$cur=$1; if(!$f{$cur}){open G,'<:raw',$cur or die "no $cur"; my $x=<G>; close G; $f{$cur}{crlf}=$x=~/\r\n/; $x=~s/\r//g; $f{$cur}{t}=$x}; next}
 my($o,$w)=($2,$3); $n++; my $c=()=$f{$cur}{t}=~/\Q$o\E/g; if($c!=1){print "BLOCK $n in $cur: $c matches: ".substr($o,0,140)."\n";$bad=1;next} my $i=index($f{$cur}{t},$o); substr($f{$cur}{t},$i,length $o)=$w; }
my $r=substr($t,pos($t)//0); if($r=~/\S/){print "UNPARSED: ".substr($r,0,200)."\n";$bad=1} if($bad){print "nothing written\n";exit 1}
for my $k(keys %f){my $x=$f{$k}{t}; $x=~s/\n/\r\n/g if $f{$k}{crlf}; open G,'>:raw',$k; print G $x; close G} print "ok $n blocks\n";
