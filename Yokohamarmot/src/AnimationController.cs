using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Forms = System.Windows.Forms;
using Drawing = System.Drawing;

namespace CodexDesktopPet
{
    internal sealed class Animation
    {
        public int Row;
        public int[] Frames;
        public int[] Durations;
    }

    internal sealed partial class PetApplication
    {
        private const int CellWidth = 192;
        private const int CellHeight = 208;

        private readonly Dictionary<string, Animation> animations = new Dictionary<string, Animation>();
        private readonly BitmapSource[,] frames = new BitmapSource[11, 8];
        private string currentAnimation = "idle";
        private int frameIndex;
        private int animationLoops = -1;
        private bool hasLookDirections;
        private DateTime nextFrameAt;
        private void BuildAnimations()
        {
            RegisterExtras();
            animations["idle"] = new Animation { Row = 0, Frames = new[] { 0, 1, 2, 3, 4, 5 }, Durations = new[] { 280, 110, 110, 140, 140, 320 } };
            animations["right"] = new Animation { Row = 1, Frames = new[] { 0, 1, 2, 3, 4, 5, 6, 7 }, Durations = new[] { 120, 120, 120, 120, 120, 120, 120, 220 } };
            animations["left"] = new Animation { Row = 2, Frames = new[] { 0, 1, 2, 3, 4, 5, 6, 7 }, Durations = new[] { 120, 120, 120, 120, 120, 120, 120, 220 } };
            animations["wave"] = new Animation { Row = 3, Frames = new[] { 0, 1, 2, 3 }, Durations = new[] { 140, 140, 520, 280 } };
            animations["jump"] = new Animation { Row = 4, Frames = new[] { 0, 1, 2, 3, 4 }, Durations = new[] { 140, 140, 140, 140, 280 } };
            animations["failed"] = new Animation { Row = 5, Frames = new[] { 0, 1, 2, 3, 4, 5, 6, 7 }, Durations = new[] { 140, 140, 140, 140, 140, 140, 140, 240 } };
            // Event-only cuts from the shared failure row. Keep all 32 menu actions unchanged.
            animations["scream"] = new Animation { Row=5, Frames=new[] { 0,1,2,3,4 }, Durations=new[] { 140,160,210,450,180 } };
            animations["sad"] = new Animation { Row=5, Frames=new[] { 0,5,6,7 }, Durations=new[] { 140,210,260,900 } };
            animations["waiting"] = new Animation { Row = 6, Frames = new[] { 0, 1, 2, 3, 4, 5 }, Durations = new[] { 150, 150, 150, 150, 150, 260 } };
            animations["thinking"] = new Animation { Row = 7, Frames = new[] { 0, 1, 2, 3, 4, 5 }, Durations = new[] { 120, 120, 120, 120, 120, 220 } };
            animations["review"] = new Animation { Row = 8, Frames = new[] { 0, 1, 2, 3, 4, 5 }, Durations = new[] { 150, 190, 240, 380, 190, 280 } };
        }

        private static bool HasVisiblePixels(BitmapSource source, Int32Rect area)
        {
            FormatConvertedBitmap converted = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0.0);
            int stride = area.Width * 4;
            byte[] pixels = new byte[stride];
            for (int y = area.Y; y < area.Y + area.Height; ++y)
            {
                converted.CopyPixels(new Int32Rect(area.X, y, area.Width, 1), pixels, stride, 0);
                for (int index = 3; index < pixels.Length; index += 4)
                    if (pixels[index] != 0) return true;
            }
            return false;
        }

        private bool preview, follow = true;
        // 0..10 are base rows. Subsequent indices select catalog entries, including multi-row dances.
        private readonly ShuffleDeck shuffle=new ShuffleDeck();
        private Animation demoMotion;
        private int demoCol;
        private int TrackCount { get { return 11 + extras.Length; } }
        // sequence を持つ動作では再生順とシート上の列番号が異なる。
        private int TrackFrame(int row, int col)
        {
            return row < 11 ? col : animations[extras[row-11].id].Frames[col];
        }

        private void NextShuffleMotion()
        {
            demoMotion=animations[shuffle.Draw(random,gesturesPool)];
            demoCol=0;
        }

        private void AdvancePreview(DateTime now)
        {
            if(demoMotion==null || now<nextFrameAt) return;
            if(++demoCol==demoMotion.Frames.Length) NextShuffleMotion();
            SetFrame(demoMotion.Row,demoMotion.Frames[demoCol]);
            int delay=demoMotion.Durations[demoCol];
            nextFrameAt=nextFrameAt.AddMilliseconds(delay);
            if(nextFrameAt<=now) nextFrameAt=now.AddMilliseconds(delay);
        }
        private static readonly string[] names = { "idle","right","left","wave","jump","failed","waiting","thinking","review" };

        private int Count(int row)
        {
            if (row >= 11) return animations[extras[row-11].id].Frames.Length;
            if (row == 0) return 7;
            return row < 9 ? animations[names[row]].Frames.Length : 8;
        }

        private void StartShuffle()
        {
            StartIdle();
            preview=true;
            shuffle.Reset();
            NextShuffleMotion();
            SetFrame(demoMotion.Row,demoMotion.Frames[0]);
            nextFrameAt=DateTime.UtcNow.AddMilliseconds(demoMotion.Durations[0]);
            if(timer.IsEnabled) ScheduleNext();
        }

        private void HoldPose(int row,int col)
        {
            StartIdle();
            preview=true;
            demoMotion=null;
            SetFrame(row,col);
            Breathe(true);
            if(timer.IsEnabled) ScheduleNext();
        }

        private void CheckShuffle()
        {
            StartShuffle();
            var rows=new HashSet<int>();
            for(int i=0;i<gesturesPool.Count;i++)
            {
                Animation current=demoMotion;
                if(!rows.Add(current.Row)) throw new InvalidOperationException("Duplicate motion");
                for(int j=0;j<current.Frames.Length;j++)
                {
                    if (shownRow!=current.Row || shownColumn!=current.Frames[j])
                        throw new InvalidOperationException("Shuffle frame");
                    AdvancePreview(nextFrameAt);
                }
            }
            StartIdle();
        }

        private BitmapSource LoadAtlas()
        {
            string[] candidates =
            {
                Path.Combine(baseDirectory, "spritesheet.png"),
                Path.Combine(baseDirectory, "assets", "spritesheet.png")
            };
            foreach (string path in candidates)
            {
                if (File.Exists(path))
                {
                    try { return LoadBitmap(File.OpenRead(path)); }
                    catch { }
                }
            }
            Stream embedded = Assembly.GetExecutingAssembly().GetManifestResourceStream("CodexDesktopPet.Atlas.png");
            if (embedded == null) throw new FileNotFoundException("The embedded sprite atlas is missing.");
            return LoadBitmap(embedded);
        }

        private static BitmapSource LoadBitmap(Stream stream, int height = 2288)
        {
            using (stream)
            {
                BitmapImage bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.StreamSource = stream;
                bitmap.EndInit();
                bitmap.Freeze();
                if (bitmap.PixelWidth != 1536 || bitmap.PixelHeight != height) throw new InvalidDataException("Sprite atlas must be 1536x" + height + ".");
                return bitmap;
            }
        }

        private void SetAnimation(string name, int loops)
        {
            eventPlaying = false;
            if(glasses!=null) { CancelMonitorClick(); UpdateMonitor(); }
            Breathe(false);
            life=Life.Free;
            preview=false;
            demoMotion=null;
            if(name!="left" && name!="right") turn.Angle=0;
            currentAnimation = name;
            frameIndex = 0;
            animationLoops = loops;
            Animation animation = animations[name];
            SetFrame(animation.Row, animation.Frames[0]);
            nextFrameAt = DateTime.UtcNow.AddMilliseconds(animation.Durations[0]);
            if(timer.IsEnabled) ScheduleNext();
            
        }

        private void SetFrame(int row, int column)
        {
            if (row == shownRow && column == shownColumn) return;
            petImage.Source = GetFrame(row,column);
            ApplyPose(row,column);
            shownRow=row;
            shownColumn=column;
        }


        // Keep the same head scale as idle. Movement bounds remain unchanged.
        private static readonly double[] JumpScale = {1.16,1.15,1.16,1.15,1.14};
        private static readonly double[] JumpOffset = {-16,-14,-12,-13,-15};
        private readonly ScaleTransform poseSize=new ScaleTransform();
        private readonly TranslateTransform poseLift=new TranslateTransform();
        // 接地中の足を左 x=48、右 x=135 付近に固定する。原画の中央からの差分。
        private static readonly double[] ClapOffset = {24,5,-17,-28,-27,0,25,32};
        private void ApplyPose(int row,int col)
        {
            // Scale sleep and cheer around the ground line (y=200 in a 208 px cell).
            string id = row >= 11 ? extras[row-11].id : null;
            const double CheerScale = 1.10;
            double x = id == "clap" ? ClapOffset[col % ClapOffset.Length] * scale : 0;
            if (poseLift.X != x) poseLift.X = x;
            double factor = row == 4 ? JumpScale[col] : (id == "sleep" ? 1.16 : id == "bounce" ? CheerScale : 1.0);
            double offset = row == 4 ? JumpOffset[col] : (200 - CellHeight / 2.0) * (1 - factor);
            if (poseSize.ScaleX != factor) poseSize.ScaleX=poseSize.ScaleY=factor;
            if (poseLift.Y != offset * scale) poseLift.Y = offset * scale;
        }

        private int shownRow=-1, shownColumn=-1;
        private BitmapSource mainAtlas;
        // 追加シートは初回の再生時に展開。終了後はGCが回収できるようにする。
        private WeakReference extraAtlas;
        private int extraRows;

        private BitmapSource GetFrame(int row,int column)
        {
            if(row < 11 && frames[row,column] != null) return frames[row,column];
            BitmapSource atlas = mainAtlas;
            int y=row, x=column;
            if(row>=11)
            {
                Motion spec=extras[row-11];
                atlas = extraAtlas == null ? null : extraAtlas.Target as BitmapSource;
                if (atlas == null)
                {
                    Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(
                        "CodexDesktopPet.Extra.png");
                    if (stream == null) throw new InvalidDataException("Missing spritesheet-extra.png");
                    atlas = LoadBitmap(stream, extraRows * CellHeight);
                    extraAtlas = new WeakReference(atlas);
                }
                y=spec.row+column/8;
                x=column%8;
            }
            var crop=new CroppedBitmap(atlas,new Int32Rect(x*CellWidth,y*CellHeight,CellWidth,CellHeight));
            crop.Freeze();
            if(row<11) frames[row,column]=crop;
            return crop;
        }

        public sealed class Motion
        {
            public string id { get; set; }
            public string name { get; set; }
            public int row { get; set; }
            public int frames { get; set; }
            public int frameMs { get; set; }
            public int[] sequence { get; set; }
            public int[] delays { get; set; }
            public int holdLastMs { get; set; }
        }
        public sealed class Catalog
        {
            public int rows { get; set; }
            public Motion[] animations { get; set; }
        }
        private Motion[] extras;

        private void RegisterExtras()
        {
            using(var reader=new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream(
                "CodexDesktopPet.Motions.json")))
            {
                var catalog = new JavaScriptSerializer().Deserialize<Catalog>(reader.ReadToEnd());
                if (catalog == null || catalog.rows < 1 || catalog.animations == null)
                    throw new InvalidDataException("Invalid motions.json");
                extraRows = catalog.rows;
                extras = catalog.animations;
            }
            for(int iMotion=0;iMotion<extras.Length;iMotion++)
            {
                var spec=extras[iMotion];
                int capacity = extraRows * 8;
                if(spec.row<0 || spec.frames<1 || spec.row*8+spec.frames>capacity || spec.frameMs<1)
                    throw new InvalidDataException("Invalid motion: "+spec.id);
                int count=spec.sequence==null ? spec.frames : spec.sequence.Length;
                if(count==0 || (spec.delays!=null && spec.delays.Length!=count))
                    throw new InvalidDataException("Invalid sequence: "+spec.id);
                var a=new Animation {Row=11+iMotion,Frames=new int[count],Durations=new int[count]};
                for(int i=0;i<count;i++)
                {
                    a.Frames[i]=spec.sequence==null ? i : spec.sequence[i];
                    a.Durations[i]=spec.delays==null ? spec.frameMs : spec.delays[i];
                    if(a.Frames[i]<0 || a.Frames[i]>=spec.frames || a.Durations[i]<1)
                        throw new InvalidDataException("Invalid frame: "+spec.id);
                }
                if(spec.holdLastMs>0) a.Durations[count-1]=spec.holdLastMs;
                animations.Add(spec.id,a);
            }
        }
    }
}
