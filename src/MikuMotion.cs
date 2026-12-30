using System;

namespace MacShell
{
    // The simulation knows only a rectangle and numeric pose IDs from a user's sprite pack.
    sealed partial class MikuMotion
    {
        internal enum Mode { Walk, Rest, Held, Falling, Land, Wall, Ceiling, Ledge, Approach, Watch }
        internal Mode State { get; private set; }
        internal double X, Y;
        internal int Facing = 1;
        internal bool Detailed, FullPack;
        // A complete set is a collection of separate actions, not a 55-frame loop.
        // Keep the frame sequences shared with the gallery in settings.
        internal sealed class ActionClip
        {
            internal readonly string Name;
            internal readonly int Milliseconds;
            internal readonly int[] Frames;
            internal ActionClip(string name, int ms, params int[] frames)
            {
                Name=name; Milliseconds=ms; Frames=frames;
            }
            internal int At(double seconds) { return Frames[(int)(seconds*1000/Milliseconds)%Frames.Length]; }
            internal double Length { get { return Frames.Length*Milliseconds/1000.0; } }
        }
        static readonly ActionClip Wall = new ActionClip("По стене",125,13,12,14,12,13,52,14,12);
        static readonly ActionClip Ceiling = new ActionClip("По потолку",145,25,23,24,23,25,53,24,23);
        static readonly ActionClip Read = new ActionClip("Читает",240,30,31,31,32,31,33,31,32,31,33,31,30);
        internal static readonly ActionClip[] Breaks = {
            new ActionClip("Лук-порей",210,11,15,16,17,16,17,16,17,16,15,11),
            new ActionClip("Прячется в коробке",210,48,20,20,21,20,21,20,21,21,22,22,48,1),
            Read,
            new ActionClip("Выращивает росток",245,38,38,39,39,40,40,41,41,41,38),
            new ActionClip("Мечтает",275,54,26,26,27,27,28,29,28,29,26,54),
            new ActionClip("Взмах рукой",210,34,35,36,35,36,35,36,37,37,1),
            new ActionClip("Сюрприз",245,42,42,43,44,43,44,45,46,46,45,46,46),
            new ActionClip("Потягивается",210,48,49,50,51,50,51,50,49,48,1),
            new ActionClip("Маленькая подруга",245,54,26,27,26,28,29,28,26,54,55,55,54,11)
        };
        internal static readonly ActionClip[] Moves = {
            new ActionClip("Гуляет",100,1,2,1,3,1,2,1,3,1,2,1,3),
            new ActionClip("На весу",155,5,6,5,7,9,7,5,6,8,10,8,6),
            new ActionClip("Падает и приземляется",145,4,4,47,4,18,19,19,11,11),
            Wall,Ceiling
        };
        internal bool Held { get { return State == Mode.Held; } }
        internal int Pose { get; private set; }
        internal bool Moving { get { return State == Mode.Walk || State == Mode.Approach; } }
        internal const double WalkSpeed=62;
        internal bool AtExit(double dt)
        {
            double distance=Facing>0?right-X:X;
            return State==Mode.Walk && dt>0 && distance<=WalkSpeed*Math.Min(.08,dt);
        }
        bool started, window;
        double time, vx, vy, right, bottom, carryX, carryY, edge, top, floor, cool;
        double nextRest = 7;
        int wall, nextBreak;
        ActionClip resting;
        static double Clip(double value, double max) { return Math.Max(0,Math.Min(max,value)); }
        void Enter(Mode mode) { State=mode; time=0; }
        internal void Bounds(double width, double height)
        {
            right=Math.Max(0,width); bottom=Math.Max(0,height);
            if (!started) { X=right*.64; started=true; }
            if(Held)return;
            X=Clip(X,right); Y=Clip(Y,bottom);
            if (State==Mode.Walk || State==Mode.Rest || State==Mode.Land || Interested) Y=bottom;
        }
        internal void Pick(double x, double y)
        {
            LeaveVideo();
            carryX=x-X; carryY=y-Y;
            window=false; vx=vy=0; Enter(Mode.Held); Pose=7;
        }
        internal void Drag(double x,double y,bool transferred=false)
        {
            if (!Held) return;
            // While grabbed the sprite may straddle a seam. Changing origins
            // must not turn a single pixel of mouse travel into a throw.
            double newX=x-carryX;
            vx=transferred?0:Math.Max(-300,Math.Min(300,.45*vx+(newX-X)*22));
            X=newX; Y=y-carryY;
        }
        internal void Release()
        {
            if(!Held) return;
            X=Clip(X,right);Y=Clip(Y,bottom);
            if(Detailed && (X<=12 || right-X<=12) && Y>8 && Y<bottom-10) Climb(X<right/2?-1:1,false);
            else Drop();
        }
        void Drop()
        {
            window=false; Enter(Mode.Falling); vy=0; Pose=4; cool=3;
        }
        void Climb(int side, bool byWindow)
        {
            window=byWindow; wall=Facing=side; X=window?edge:(wall<0?0:right);
            vx=vy=0; Enter(Mode.Wall); Pose=13;
        }
        // Catch either side of a normal foreground window, without moving it.
        internal void Ledge(bool valid, double leftEdge, double rightEdge, double roof, double sill)
        {
            if (!Detailed) return;
            if(window && (State==Mode.Wall || State==Mode.Ledge)) {
                if(!valid || Math.Abs(edge-(wall>0?leftEdge:rightEdge))>4 || Math.Abs(top-roof)>4) Drop();
                return;
            }
            if (!valid || cool>0 || State!=Mode.Walk || roof<0 || roof>=bottom-95 || sill<bottom-110) return;
            double x=Facing>0?leftEdge:rightEdge;
            if (x<0 || x>right || Math.Abs(x-X)>8) return;
            edge=x; top=roof; floor=bottom; Climb(Facing,true);
        }
        internal void Step(double seconds)
        {
            double dt=Math.Max(0,Math.Min(.08,seconds));
            time+=dt; cool-=dt; videoCooldown-=dt;
            switch(State)
            {
                case Mode.Approach:
                case Mode.Watch:
                    WatchStep(dt);
                    break;
                case Mode.Walk:
                    Pose=0; X+=Facing*WalkSpeed*dt;
                    if(X<=0 || X>=right) {
                        X=Clip(X,right);
                        if(Detailed && bottom>80 && right>0) Climb(X<=0?-1:1,false);
                        else Facing=X<=0?1:-1;
                    }
                    else if(time>=nextRest){
                        Enter(Mode.Rest);
                        resting=FullPack?Breaks[nextBreak]:null;
                        if(FullPack) nextBreak=(nextBreak+1)%Breaks.Length;
                        nextRest=FullPack ? 5.5+(nextBreak*3%5)*.8 : 10;
                        Pose=resting==null?11:resting.Frames[0];
                    }
                    break;
                case Mode.Rest:
                    Pose=resting!=null?resting.At(time):(time<1.3?11:26);
                    if(time>=(resting!=null?resting.Length:2.5)) { Enter(Mode.Walk); Pose=0; }
                    break;
                case Mode.Held:
                    Pose=Math.Abs(vx)>140 ? (vx<0?9:10) : Math.Abs(vx)>25 ? (vx<0?7:8) : 5+(int)(time*5)%2;
                    vx*=Math.Exp(-9*dt); break;
                case Mode.Falling:
                    Pose=FullPack && time>.22 && time<.46?47:4;
                    vy=Math.Min(1400,vy+1750*dt); Y+=vy*dt; X=Clip(X+vx*dt,right);
                    if(Y>=bottom) {Y=bottom; vx=vy=0; Enter(Mode.Land);Pose=18;}
                    break;
                case Mode.Land:
                    Pose=time<.15?18:19;
                    if(time>.32){ Enter(Mode.Walk); if(X<=1 || X>=right-1) Facing=X<=1?1:-1; }
                    break;
                case Mode.Wall:
                    Y=Math.Max(0,Y-dt*91);
                    Pose=FullPack?Wall.At(time):Wall.Frames[(int)(time*8)%4];
                    if(window && (bottom!=floor || top>bottom)) Drop();
                    else if(window && Y<=top) { Y=top; X=Clip(X+wall*63,right); Enter(Mode.Ledge); }
                    else if(!window && Y<=0) { Facing=-wall; Enter(Mode.Ceiling); }
                    break;
                case Mode.Ceiling:
                    X=Clip(X+Facing*81*dt,right);
                    Pose=FullPack?Ceiling.At(time):Ceiling.Frames[(int)(time*7)%4];
                    if(time>3.5 || X==0 || X==right) Drop();
                    break;
                case Mode.Ledge:
                    Pose=FullPack?Read.At(time):Read.Frames[2+(int)(time*5)%4];
                    if(time>3.2) { X=Clip(edge,right); Facing=-wall; vx=Facing*75; Drop(); }
                    break;
            }
        }
    }
}
