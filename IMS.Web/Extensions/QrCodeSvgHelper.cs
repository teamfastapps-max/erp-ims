using System;
using System.Collections.Generic;
using System.Text;

namespace IMS.Web.Extensions
{
    /// <summary>
    /// Generates standard ISO/IEC 18004 QR Code SVG markup (Versions 1-4, Byte mode, ECC Level M).
    /// </summary>
    public static class QrCodeSvgHelper
    {
        private static readonly byte[] GfExp = new byte[512];
        private static readonly byte[] GfLog = new byte[256];

        static QrCodeSvgHelper()
        {
            int x = 1;
            for (int i = 0; i < 255; i++)
            {
                GfExp[i] = (byte)x;
                GfLog[x] = (byte)i;
                x <<= 1;
                if ((x & 0x100) != 0) x ^= 0x11D;
            }
            for (int i = 255; i < 512; i++)
            {
                GfExp[i] = GfExp[i - 255];
            }
        }

        public static string GenerateSvg(string content, int pixelSize = 72, string darkColor = "#1b2230")
        {
            if (string.IsNullOrWhiteSpace(content))
                content = "IMS-STUDENT-ID";

            byte[] payload = Encoding.UTF8.GetBytes(content.Trim());
            if (payload.Length > 62)
                payload = payload[..62];

            // Pick smallest Version (1..4) at EC Level M (ecBits = 0)
            // Tuple: (version, size, alignCenter, dataCapBytes, ecPerBlock, blocks)
            (int Ver, int Size, int Align, int DataCap, int EcPerBlock, int Blocks) spec =
                payload.Length <= 14 ? (1, 21, 0, 16, 10, 1) :
                payload.Length <= 26 ? (2, 25, 18, 28, 16, 1) :
                payload.Length <= 42 ? (3, 29, 22, 44, 26, 1) :
                                       (4, 33, 26, 64, 18, 2);

            byte[] dataCodewords = BuildDataCodewords(payload, spec.DataCap);
            byte[] finalStream = BuildInterleavedCodewords(dataCodewords, spec.EcPerBlock, spec.Blocks);

            var bestMatrix = BuildBestMatrix(spec.Size, spec.Align, spec.Ver, finalStream);
            int viewSize = spec.Size + 2; // 1-module quiet zone

            var sb = new StringBuilder();
            sb.Append($"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{pixelSize}\" height=\"{pixelSize}\" viewBox=\"0 0 {viewSize} {viewSize}\" shape-rendering=\"crispEdges\" role=\"img\" aria-label=\"Student verification QR code\">");
            sb.Append($"<rect width=\"{viewSize}\" height=\"{viewSize}\" fill=\"#ffffff\"/>");
            for (int r = 0; r < spec.Size; r++)
            {
                for (int c = 0; c < spec.Size; c++)
                {
                    if (bestMatrix[r, c])
                    {
                        sb.Append($"<rect x=\"{c + 1}\" y=\"{r + 1}\" width=\"1\" height=\"1\" fill=\"{darkColor}\"/>");
                    }
                }
            }
            sb.Append("</svg>");
            return sb.ToString();
        }

        private static byte[] BuildDataCodewords(byte[] payload, int dataCap)
        {
            var bits = new List<int>(dataCap * 8);
            void AppendBits(int val, int count)
            {
                for (int i = count - 1; i >= 0; i--)
                    bits.Add((val >> i) & 1);
            }

            AppendBits(0b0100, 4); // Byte mode indicator
            AppendBits(payload.Length, 8);
            foreach (byte b in payload)
                AppendBits(b, 8);

            int maxBits = dataCap * 8;
            int term = Math.Min(4, maxBits - bits.Count);
            for (int i = 0; i < term; i++) bits.Add(0);
            while (bits.Count % 8 != 0) bits.Add(0);

            var bytes = new List<byte>(dataCap);
            for (int i = 0; i < bits.Count; i += 8)
            {
                byte v = 0;
                for (int b = 0; b < 8; b++) v = (byte)((v << 1) | bits[i + b]);
                bytes.Add(v);
            }

            byte[] pads = { 0xEC, 0x11 };
            int p = 0;
            while (bytes.Count < dataCap)
            {
                bytes.Add(pads[p++ % 2]);
            }

            return bytes.ToArray();
        }

        private static byte[] BuildInterleavedCodewords(byte[] data, int ecPerBlock, int blocks)
        {
            int blockLen = data.Length / blocks;
            var dataBlocks = new byte[blocks][];
            var ecBlocks = new byte[blocks][];
            byte[] genPoly = BuildRsGenerator(ecPerBlock);

            for (int b = 0; b < blocks; b++)
            {
                dataBlocks[b] = new byte[blockLen];
                Array.Copy(data, b * blockLen, dataBlocks[b], 0, blockLen);
                ecBlocks[b] = ComputeRsRemainder(dataBlocks[b], genPoly, ecPerBlock);
            }

            var result = new List<byte>(data.Length + blocks * ecPerBlock);
            for (int i = 0; i < blockLen; i++)
                for (int b = 0; b < blocks; b++)
                    result.Add(dataBlocks[b][i]);

            for (int i = 0; i < ecPerBlock; i++)
                for (int b = 0; b < blocks; b++)
                    result.Add(ecBlocks[b][i]);

            return result.ToArray();
        }

        private static byte GfMul(byte a, byte b)
        {
            if (a == 0 || b == 0) return 0;
            return GfExp[GfLog[a] + GfLog[b]];
        }

        private static byte[] BuildRsGenerator(int degree)
        {
            byte[] poly = new byte[degree];
            poly[degree - 1] = 1;
            int root = 1;
            for (int i = 0; i < degree; i++)
            {
                for (int j = 0; j < degree; j++)
                {
                    poly[j] = GfMul(poly[j], (byte)root);
                    if (j + 1 < degree) poly[j] ^= poly[j + 1];
                }
                root = GfMul((byte)root, 2);
            }
            return poly;
        }

        private static byte[] ComputeRsRemainder(byte[] data, byte[] genPoly, int ecLen)
        {
            byte[] rem = new byte[ecLen];
            foreach (byte b in data)
            {
                byte factor = (byte)(b ^ rem[0]);
                Array.Copy(rem, 1, rem, 0, ecLen - 1);
                rem[ecLen - 1] = 0;
                for (int i = 0; i < ecLen; i++)
                {
                    rem[i] ^= GfMul(genPoly[i], factor);
                }
            }
            return rem;
        }

        private static bool[,] BuildBestMatrix(int size, int alignCenter, int version, byte[] codewords)
        {
            var isFunc = new bool[size, size];
            var baseMods = new bool[size, size];

            void SetFunc(int r, int c, bool dark)
            {
                if (r >= 0 && r < size && c >= 0 && c < size)
                {
                    baseMods[r, c] = dark;
                    isFunc[r, c] = true;
                }
            }

            void DrawFinder(int topR, int leftC)
            {
                for (int dr = -1; dr <= 7; dr++)
                {
                    for (int dc = -1; dc <= 7; dc++)
                    {
                        int r = topR + dr;
                        int c = leftC + dc;
                        if (r < 0 || r >= size || c < 0 || c >= size) continue;
                        bool dark = dr >= 0 && dr <= 6 && dc >= 0 && dc <= 6 &&
                                    (dr == 0 || dr == 6 || dc == 0 || dc == 6 ||
                                     (dr >= 2 && dr <= 4 && dc >= 2 && dc <= 4));
                        SetFunc(r, c, dark);
                    }
                }
            }

            DrawFinder(0, 0);
            DrawFinder(0, size - 7);
            DrawFinder(size - 7, 0);

            // Timing patterns
            for (int i = 8; i < size - 8; i++)
            {
                bool dark = (i % 2) == 0;
                if (!isFunc[6, i]) SetFunc(6, i, dark);
                if (!isFunc[i, 6]) SetFunc(i, 6, dark);
            }

            // Alignment pattern for V2+
            if (alignCenter > 0)
            {
                for (int dr = -2; dr <= 2; dr++)
                {
                    for (int dc = -2; dc <= 2; dc++)
                    {
                        int dist = Math.Max(Math.Abs(dr), Math.Abs(dc));
                        SetFunc(alignCenter + dr, alignCenter + dc, dist != 1);
                    }
                }
            }

            // Dark module & Reserve format info strips
            SetFunc(4 * version + 9, 8, true);
            for (int i = 0; i <= 8; i++)
            {
                if (!isFunc[8, i]) isFunc[8, i] = true;
                if (!isFunc[i, 8]) isFunc[i, 8] = true;
            }
            for (int i = 0; i < 8; i++)
            {
                if (!isFunc[8, size - 1 - i]) isFunc[8, size - 1 - i] = true;
                if (i < 7 && !isFunc[size - 1 - i, 8]) isFunc[size - 1 - i, 8] = true;
            }

            // Place codeword bits in zig-zag order
            int bitIdx = 0;
            int totalBits = codewords.Length * 8;
            for (int right = size - 1; right >= 1; right -= 2)
            {
                if (right == 6) right = 5;
                for (int vert = 0; vert < size; vert++)
                {
                    for (int j = 0; j < 2; j++)
                    {
                        int col = right - j;
                        bool upward = ((right + 1) & 2) == 0;
                        int row = upward ? size - 1 - vert : vert;
                        if (!isFunc[row, col] && bitIdx < totalBits)
                        {
                            bool bit = ((codewords[bitIdx >> 3] >> (7 - (bitIdx & 7))) & 1) != 0;
                            baseMods[row, col] = bit;
                            bitIdx++;
                        }
                    }
                }
            }

            // Pick lowest-penalty mask among 0..7
            int bestScore = int.MaxValue;
            bool[,]? best = null;
            for (int mask = 0; mask < 8; mask++)
            {
                var candidate = (bool[,])baseMods.Clone();
                for (int r = 0; r < size; r++)
                {
                    for (int c = 0; c < size; c++)
                    {
                        if (!isFunc[r, c] && InvertByMask(mask, r, c))
                            candidate[r, c] = !candidate[r, c];
                    }
                }
                ApplyFormatBits(candidate, size, mask);
                int score = ComputePenalty(candidate, size);
                if (score < bestScore)
                {
                    bestScore = score;
                    best = candidate;
                }
            }

            return best!;
        }

        private static bool InvertByMask(int mask, int r, int c) => mask switch
        {
            0 => (r + c) % 2 == 0,
            1 => r % 2 == 0,
            2 => c % 3 == 0,
            3 => (r + c) % 3 == 0,
            4 => ((r / 2) + (c / 3)) % 2 == 0,
            5 => ((r * c) % 2) + ((r * c) % 3) == 0,
            6 => (((r * c) % 2) + ((r * c) % 3)) % 2 == 0,
            _ => (((r + c) % 2) + ((r * c) % 3)) % 2 == 0
        };

        private static void ApplyFormatBits(bool[,] m, int size, int mask)
        {
            // EC Level M (00) + 3-bit mask -> BCH(15,5)
            int data = (0 << 3) | mask;
            int rem = data;
            for (int i = 0; i < 10; i++)
                rem = (rem << 1) ^ (((rem >> 9) & 1) * 0x537);
            int bits = ((data << 10) | rem) ^ 0x5412;

            for (int i = 0; i <= 5; i++) m[8, i] = ((bits >> i) & 1) != 0;
            m[8, 7] = ((bits >> 6) & 1) != 0;
            m[8, 8] = ((bits >> 7) & 1) != 0;
            m[7, 8] = ((bits >> 8) & 1) != 0;
            for (int i = 9; i < 15; i++) m[14 - i, 8] = ((bits >> i) & 1) != 0;

            for (int i = 0; i < 8; i++) m[8, size - 1 - i] = ((bits >> (14 - i)) & 1) != 0;
            for (int i = 0; i < 7; i++) m[size - 1 - i, 8] = ((bits >> i) & 1) != 0;
        }

        private static int ComputePenalty(bool[,] m, int size)
        {
            int penalty = 0;
            int darkCount = 0;

            for (int r = 0; r < size; r++)
            {
                int runCol = 1;
                int runRow = 1;
                for (int c = 0; c < size; c++)
                {
                    if (m[r, c]) darkCount++;
                    if (c > 0)
                    {
                        if (m[r, c] == m[r, c - 1]) runRow++;
                        else { if (runRow >= 5) penalty += 3 + (runRow - 5); runRow = 1; }

                        if (m[c, r] == m[c - 1, r]) runCol++;
                        else { if (runCol >= 5) penalty += 3 + (runCol - 5); runCol = 1; }
                    }
                    if (r < size - 1 && c < size - 1 &&
                        m[r, c] == m[r + 1, c] && m[r, c] == m[r, c + 1] && m[r, c] == m[r + 1, c + 1])
                    {
                        penalty += 3;
                    }
                }
                if (runRow >= 5) penalty += 3 + (runRow - 5);
                if (runCol >= 5) penalty += 3 + (runCol - 5);
            }

            int total = size * size;
            int k = Math.Abs(darkCount * 20 - total * 10) / total;
            penalty += k * 10;
            return penalty;
        }
    }
}
