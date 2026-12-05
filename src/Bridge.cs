// ClairSon — pont entre l'horloge de capture et celle des prothèses (F3, F4). Portable, C# 5.
using System;

namespace ClairSon
{
    /// <summary>
    /// File d'attente stéréo avec rééchantillonnage adaptatif (Hermite cubique).
    /// Le rapport est corrigé en douceur pour garder la file autour de la cible ;
    /// au-delà du plafond on saute (compté), si elle se vide on comble par du silence (compté par le moteur).
    /// </summary>
    public sealed class ClockBridge
    {
        float[] fifo = new float[2 * 16384];
        int fRead, fCount;           // en trames
        float[] hist = new float[2 * 8192];
        int hLen;                    // trames d'entrée en attente
        double pos;                  // position fractionnaire dans hist (>= 1)
        double nominal = 1.0, adj, integ, qAvg = -1;
        public int TargetFrames { get; private set; }
        public int CapFrames { get; private set; }
        public double OutRate { get; private set; }
        public long Jumps;
        public double Ratio { get { return nominal * (1 + adj); } }
        public double Adjust { get { return adj; } }
        public double QueueAvgFrames { get { return qAvg; } }
        public int Count { get { return fCount; } }

        public void Configure(double inRate, double outRate, double targetMs, double capMs)
        {
            nominal = inRate / outRate;
            OutRate = outRate;
            TargetFrames = (int)(targetMs * 0.001 * outRate);
            CapFrames = (int)(capMs * 0.001 * outRate);
            Clear();
        }

        public void Clear()
        {
            fRead = 0; fCount = 0; hLen = 0; pos = 1; adj = 0; integ = 0; qAvg = -1;
        }

        public void ClearQueue() { fRead = 0; fCount = 0; }

        void EnsureFifo(int extra)
        {
            int capFrames = fifo.Length / 2;
            if (fCount + extra <= capFrames) return;
            int nc = capFrames;
            while (nc < fCount + extra) nc *= 2;
            float[] nf = new float[nc * 2];
            for (int i = 0; i < fCount; i++)
            {
                int s = ((fRead + i) % capFrames) * 2;
                nf[2 * i] = fifo[s]; nf[2 * i + 1] = fifo[s + 1];
            }
            fifo = nf; fRead = 0;
        }

        void FifoWrite(float l, float r)
        {
            int capFrames = fifo.Length / 2;
            int w = (fRead + fCount) % capFrames;
            fifo[2 * w] = l; fifo[2 * w + 1] = r;
            fCount++;
        }

        /// <summary>Ajoute des trames stéréo à la cadence d'entrée.</summary>
        public void Push(float[] src, int frames)
        {
            if (hLen + frames > hist.Length / 2)
            {
                float[] nh = new float[(hLen + frames) * 2 + 1024];
                Array.Copy(hist, nh, hLen * 2);
                hist = nh;
            }
            Array.Copy(src, 0, hist, hLen * 2, frames * 2);
            hLen += frames;
            double step = nominal * (1 + adj);
            int maxOut = (int)((hLen - pos) / step) + 4;
            EnsureFifo(maxOut);
            // besoin de hist[i-1 .. i+2]
            while (pos + 2 < hLen)
            {
                int i = (int)pos;
                double t = pos - i;
                if (t == 0)
                {
                    FifoWrite(hist[2 * i], hist[2 * i + 1]);
                }
                else
                {
                    FifoWrite((float)Hermite(hist[2 * i - 2], hist[2 * i], hist[2 * i + 2], hist[2 * i + 4], t),
                              (float)Hermite(hist[2 * i - 1], hist[2 * i + 1], hist[2 * i + 3], hist[2 * i + 5], t));
                }
                pos += step;
                if (Math.Abs(pos - Math.Round(pos)) < 1e-9) pos = Math.Round(pos);
            }
            // garder une trame d'historique avant la position courante
            int keepFrom = (int)pos - 1;
            if (keepFrom > 0)
            {
                Array.Copy(hist, keepFrom * 2, hist, 0, (hLen - keepFrom) * 2);
                hLen -= keepFrom;
                pos -= keepFrom;
            }
        }

        static double Hermite(double xm1, double x0, double x1, double x2, double t)
        {
            double c1 = 0.5 * (x1 - xm1);
            double c2 = xm1 - 2.5 * x0 + 2 * x1 - 0.5 * x2;
            double c3 = 0.5 * (x2 - xm1) + 1.5 * (x0 - x1);
            return ((c3 * t + c2) * t + c1) * t + x0;
        }

        /// <summary>Retire jusqu'à frames trames (cadence de sortie).</summary>
        public int Pop(float[] dst, int frames)
        {
            int n = Math.Min(frames, fCount);
            int capFrames = fifo.Length / 2;
            for (int i = 0; i < n; i++)
            {
                int s = ((fRead + i) % capFrames) * 2;
                dst[2 * i] = fifo[s]; dst[2 * i + 1] = fifo[s + 1];
            }
            fRead = (fRead + n) % capFrames;
            fCount -= n;
            return n;
        }

        /// <summary>
        /// À appeler après chaque écriture vers la sortie : queued = trames encore dans le tampon de sortie.
        /// Ajuste le rapport ; saute si la file totale dépasse le plafond.
        /// </summary>
        /// <returns>true si un saut a eu lieu.</returns>
        public bool Observe(int queued, double dtSeconds)
        {
            double q = queued + fCount;
            if (q > CapFrames)
            {
                int drop = (int)Math.Min(fCount, q - TargetFrames);
                if (drop > 0)
                {
                    DropWithFade(drop);
                    Jumps++;
                    qAvg = queued + fCount;
                    integ = 0;
                    return true;
                }
            }
            if (qAvg < 0) qAvg = q;
            double a = Math.Min(1.0, dtSeconds / 0.5);
            qAvg += (q - qAvg) * a;
            double err = (qAvg - TargetFrames) / OutRate;     // secondes
            integ = Db.Clamp(integ + err * dtSeconds, -0.5, 0.5);
            adj = Db.Clamp(0.25 * err + 0.02 * integ, -0.006, 0.006);
            return false;
        }

        void DropWithFade(int drop)
        {
            // fondu croisé de 64 trames entre l'ancien et le nouveau point de lecture
            int capFrames = fifo.Length / 2;
            int x = Math.Min(64, fCount - drop);
            for (int i = 0; i < x; i++)
            {
                double w = (i + 0.5) / x;
                int a = ((fRead + i) % capFrames) * 2;
                int b = ((fRead + drop + i) % capFrames) * 2;
                fifo[b] = (float)(fifo[a] * (1 - w) + fifo[b] * w);
                fifo[b + 1] = (float)(fifo[a + 1] * (1 - w) + fifo[b + 1] * w);
            }
            fRead = (fRead + drop) % capFrames;
            fCount -= drop;
        }
    }
}
