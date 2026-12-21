using System;
using System.Collections.Generic;

namespace CodexDesktopPet
{
    internal static class GesturePolicy
    {
        private static readonly int[] min={5,20,60,180};
        private static readonly int[] max={15,40,120,300};
        internal static long Next(Random random,int level,long now)
        {
            if (level==4) return long.MaxValue;
            return now+random.Next(min[level]*1000,max[level]*1000+1);
        }

        internal static int Weight(string id)
        {
            switch(id)
            {
                case "idle": case "yawn": case "stretch": case "check-watch":
                case "review": case "coffee": return 8;
                case "right": case "left": case "ramen": case "doze":
                case "waiting": case "petted": case "thinking": return 4;
                case "wave": case "salute": case "jump": case "victory":
                case "sunglasses": case "guitar": case "fast-typing":
                case "wake": case "sleep": return 2;
                default: return 1;
            }
        }

        internal static string Pick(Random rng,List<string> choices)
        {
            int total=0;
            foreach(string id in choices) total+=Weight(id);
            int draw=rng.Next(total);
            foreach(string id in choices)
                if((draw-=Weight(id))<0) return id;
            throw new InvalidOperationException("Missing motion");
        }
    }

    // Called only for manual shuffle playback. Automatic gestures use the weighted policy above.
    internal sealed class ShuffleDeck
    {
        private readonly List<string> remaining=new List<string>();
        private string previous;

        internal void Reset()
        {
            remaining.Clear();
            previous=null;
        }

        internal string Draw(Random rng,List<string> choices)
        {
            if (choices.Count==0) throw new InvalidOperationException("No gestures");
            bool newRound=remaining.Count==0;
            if (newRound) remaining.AddRange(choices);
            int count=remaining.Count;
            int index=rng.Next(count);
            // Avoid repeating the previous round's last action; all choices still appear once.
            if (newRound && count>1 && remaining[index]==previous)
                index=(index+1+rng.Next(count-1))%count;
            previous=remaining[index];
            remaining[index]=remaining[count-1];
            remaining.RemoveAt(count-1);
            return previous;
        }
    }

    internal sealed class InputRate
    {
        private readonly Queue<long> bursts=new Queue<long>();
        private long last=-1000, until;
        internal void Hit(long now)
        {
            // Key-up and key-down can arrive in pairs. Count at most one burst per 65 ms.
            if (now-last<65) return;
            last=now;
            while (bursts.Count>0 && now-bursts.Peek()>=1000) bursts.Dequeue();
            bursts.Enqueue(now);
            if (bursts.Count>=8) until=now+850;
        }
        internal bool Fast(long now) { return now<until; }
    }
}
