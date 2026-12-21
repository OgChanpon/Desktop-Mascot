using System;

namespace CodexDesktopPet
{
    // Match the six original idle cells: rest, two high, two rest, settle.
    internal static class IdlePose
    {
        internal static int Stage(long elapsed,int[] durations,out int remaining)
        {
            int total=0;
            foreach(int duration in durations) total+=duration;
            int t=(int)(elapsed%total);
            for(int i=0;i<durations.Length;i++)
            {
                if(t<durations[i])
                {
                    remaining=durations[i]-t;
                    return i==1 || i==2 ? 1 : i==5 ? 2 : 0;
                }
                t-=durations[i];
            }
            throw new ArgumentException("Missing idle frame");
        }

        // Source pixels, independent of desktop scaling. Move the face and glasses
        // as a unit. Blend the collar, jacket hem and ankles into the planted feet.
        internal static byte[] Compose(byte[] pixels,int stage)
        {
            const int stride=192*4;
            if(pixels.Length!=stride*208) throw new ArgumentException("Expected a 192x208 sprite");
            var result=new byte[pixels.Length];
            for(int y=0;y<208;y++)
            {
                double shift=stage==1 ? 4-Ramp(y,99,117)-Ramp(y,156,171)-2*Ramp(y,171,191)
                                      : -1+Ramp(y,153,188);
                double source=y+shift;
                if(source<0) continue;
                int row=(int)source;
                int weight=(int)Math.Round((source-row)*256);
                if(weight==0)
                {
                    Buffer.BlockCopy(pixels,row*stride,result,y*stride,stride);
                    continue;
                }
                for(int x=0;x<stride;x++)
                {
                    int p=row*stride+x;
                    result[y*stride+x]=(byte)((pixels[p]*(256-weight)+pixels[p+stride]*weight+128)>>8);
                }
            }
            return result;
        }
        private static double Ramp(int y,int a,int b)
        {
            return Math.Min(1,Math.Max(0,(y-a)/(double)(b-a)));
        }
    }
}
