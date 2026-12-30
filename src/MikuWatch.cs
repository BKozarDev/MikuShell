using System;

namespace MacShell
{
    // The simulation receives desktop pixels and an opaque, short-lived media id.
    // No browser or media objects are held by the animation loop.
    internal struct VideoTarget
    {
        internal IntPtr Window;
        internal RECT Box;
        internal bool Playing;
        internal int Clip;
    }

    sealed partial class MikuMotion
    {
        internal static readonly ActionClip VideoPreview = new ActionClip("Смотрит YouTube",225,
            11,11,54,54,54,54,54,26,28,29,28,26,54,54,54,26,55,55,26,54);
        static readonly ActionClip Hearts = new ActionClip("Сердечки",215,26,28,29,29,28,26);
        static readonly ActionClip Surprise = new ActionClip("Удивление",220,26,55,55,26);
        static readonly ActionClip Dream = new ActionClip("Засмотрелась",270,26,27,27,26);
        IntPtr videoWindow;
        int clip, look, onward, reactionCount;
        double seatX, videoCooldown, nextReaction, reactionStart, pausedAt, lastHello;
        ActionClip reaction;
        internal bool Interested { get { return State==Mode.Approach || State==Mode.Watch; } }
        internal bool Waiting { get { return State==Mode.Watch && pausedAt>=0; } }
        internal double Lean {
            get {
                if(State!=Mode.Watch) return 0;
                if(Waiting) return -Facing*6;
                // Pivot about her feet. Keep the idle motion quieter than the video.
                return Facing*(1.4+1.2*Math.Sin(time*2.1)+(reaction!=null?2.5*Math.Sin((time-reactionStart)*9):0));
            }
        }

        internal void Notice(VideoTarget video, RECT work, double scale, double side)
        {
            if (!Interested && (State!=Mode.Walk || !video.Playing ||
                (videoCooldown>0 && video.Window==videoWindow))) return;
            var r=video.Box;
            double left=(Math.Max(r.Left,work.Left)-work.Left)/scale;
            double end=(Math.Min(r.Right,work.Right)-work.Left)/scale;
            double gap=(work.Bottom-r.Bottom)/scale;
            if(video.Window==IntPtr.Zero || (Interested && video.Window!=videoWindow) ||
                end-left<2.4*side || Math.Min(r.Bottom,work.Bottom)-Math.Max(r.Top,work.Top)<1.6*side*scale ||
                gap>Math.Max(2.5*side,(bottom+side)*.33)) {
                LeaveVideo();
                return;
            }

            // Prefer the floor just outside the browser. For a maximized or
            // snapped window use a lower corner, never the centre of the image.
            double a=left>=side+5 ? left-side-5 : left+6;
            double b=end+5<=right ? end+5 : end-side-6;
            int direction=Interested ? look : Math.Abs(X-a)<=Math.Abs(X-b) ? 1 : -1;
            double goal=Clip(direction>0?a:b,right);
            if(!Interested) {
                double distance=Math.Abs(X-goal);
                if(distance>side*1.85 || (distance>side*.85 && (goal-X)*Facing<0)) return;
                onward=Facing;
                look=direction;
                videoWindow=video.Window; clip=video.Clip;
                pausedAt=-1; reaction=null;
                Enter(Mode.Approach);
            }
            else if(Math.Abs(goal-seatX)>side*.65 || (State==Mode.Approach && !video.Playing)) {
                LeaveVideo();
                return;
            }
            if(State==Mode.Approach) seatX=goal;
            else if(!video.Playing) {
                if(pausedAt<0) { pausedAt=time; reaction=null; }
            }
            else {
                if(clip!=video.Clip || pausedAt>=0) React(clip!=video.Clip ? Surprise : Hearts);
                pausedAt=-1; clip=video.Clip;
            }
        }

        internal void LeaveVideo()
        {
            if(!Interested) return;
            videoCooldown=40; cool=3;
            Facing=onward;
            Enter(Mode.Walk);
            Pose=0;
        }

        internal void Greet()
        {
            if(State!=Mode.Watch || Waiting || time-lastHello<3) return;
            lastHello=time;
            React(Hearts);
        }

        void React(ActionClip action)
        {
            reaction=action; reactionStart=time;
            nextReaction=time+8+((reactionCount*7)%6);
        }

        void WatchStep(double dt)
        {
            if(State==Mode.Approach) {
                Pose=0;
                if(Math.Abs(seatX-X)>WalkSpeed*dt) {
                    Facing=seatX>X ? 1 : -1;
                    X+=Facing*WalkSpeed*dt;
                    return;
                }
                X=seatX; Facing=look; Pose=11;
                Enter(Mode.Watch);
                lastHello=-3; nextReaction=5.5; reactionCount=0;
                return;
            }
            if(Waiting) {
                if(time-pausedAt>=5) LeaveVideo();
                else Pose=FullPack && time-pausedAt<.85 ? 26 : 11;
                return;
            }
            // Long videos should not pin the companion to one screen indefinitely.
            if(time>=65) { LeaveVideo(); return; }
            if(time>=nextReaction) {
                int i=reactionCount++%3;
                React(i==0 ? Hearts : i==1 ? Surprise : Dream);
            }
            if(reaction!=null && time-reactionStart>=reaction.Length) reaction=null;
            Pose=!FullPack || time<.38 ? 11 : reaction==null ? 54 : reaction.At(time-reactionStart);
        }
    }
}
