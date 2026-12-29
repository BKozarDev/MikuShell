using System;

namespace MacShell
{
    // The simulation knows only a rectangle and numeric pose IDs from a user's sprite pack.
    sealed class MikuMotion
    {
        internal enum Mode { Walk, Rest, Held, Falling, Land, Wall, Ceiling, Ledge }
        internal Mode State { get; private set; }
        internal double X, Y;
        internal int Facing = 1;
        internal bool Detailed;
        internal bool Held { get { return State == Mode.Held; } }
        internal int Pose { get; private set; }
        internal bool Moving { get { return State == Mode.Walk; } }
        bool started, window;
        double time, vx, vy, right, bottom, carryX, carryY, edge, top, floor, cool;
        double nextRest = 7;
        int wall;
        static double Clip(double value, double max) { return Math.Max(0,Math.Min(max,value)); }
        void Enter(Mode mode) { State=mode; time=0; }
        internal void Bounds(double width, double height)
        {
            right=Math.Max(0,width); bottom=Math.Max(0,height);
            if (!started) { X=right*.64; started=true; }
            X=Clip(X,right); Y=Clip(Y,bottom);
            if (State==Mode.Walk || State==Mode.Rest || State==Mode.Land) Y=bottom;
        }
        internal void Pick(double x, double y)
        {
            carryX=x-X; carryY=y-Y;
            window=false; vx=vy=0; Enter(Mode.Held); Pose=7;
        }
        internal void Drag(double x,double y)
        {
            if (!Held) return;
            double newX=Clip(x-carryX,right);
            vx=Math.Max(-300,Math.Min(300,.45*vx+(newX-X)*22));
            X=newX; Y=Clip(y-carryY,bottom);
        }
        internal void Release()
        {
            if(!Held) return;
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
            time+=dt; cool-=dt;
            switch(State)
            {
                case Mode.Walk:
                    Pose=0; X+=Facing*62*dt;
                    if(X<=0 || X>=right) {
                        X=Clip(X,right);
                        if(Detailed && bottom>80 && right>0) Climb(X<=0?-1:1,false);
                        else Facing=X<=0?1:-1;
                    }
                    else if(time>=nextRest){ Enter(Mode.Rest); nextRest=10; }
                    break;
                case Mode.Rest:
                    Pose=time<1.3?11:26;
                    if(time>2.5) Enter(Mode.Walk);
                    break;
                case Mode.Held:
                    Pose=Math.Abs(vx)>140 ? (vx<0?9:10) : Math.Abs(vx)>25 ? (vx<0?7:8) : 5+(int)(time*5)%2;
                    vx*=Math.Exp(-9*dt); break;
                case Mode.Falling:
                    Pose=4; vy=Math.Min(1400,vy+1750*dt); Y+=vy*dt; X=Clip(X+vx*dt,right);
                    if(Y>=bottom) {Y=bottom; vx=vy=0; Enter(Mode.Land);Pose=18;}
                    break;
                case Mode.Land:
                    Pose=time<.15?18:19;
                    if(time>.32){ Enter(Mode.Walk); if(X<=1 || X>=right-1) Facing=X<=1?1:-1; }
                    break;
                case Mode.Wall:
                    Y=Math.Max(0,Y-dt*91);
                    Pose=new[]{13,12,14,12}[(int)(time*8)%4];
                    if(window && (bottom!=floor || top>bottom)) Drop();
                    else if(window && Y<=top) { Y=top; X=Clip(X+wall*63,right); Enter(Mode.Ledge); }
                    else if(!window && Y<=0) { Facing=-wall; Enter(Mode.Ceiling); }
                    break;
                case Mode.Ceiling:
                    X=Clip(X+Facing*81*dt,right); Pose=new[]{25,23,24,23}[(int)(time*7)%4];
                    if(time>3.5 || X==0 || X==right) Drop();
                    break;
                case Mode.Ledge:
                    Pose=new[]{31,32,31,33}[(int)(time*5)%4];
                    if(time>3.2) { X=Clip(edge,right); Facing=-wall; vx=Facing*75; Drop(); }
                    break;
            }
        }
    }
}
