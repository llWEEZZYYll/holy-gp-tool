using System;
using System.Threading.Tasks;

namespace HolyGP.Textures;

internal static class BcEncoder
{
	public static byte[] Encode(byte[] bgra, int width, int height, bool alpha)
	{
		int bw = Math.Max(1, (width + 3) / 4);
		int num = Math.Max(1, (height + 3) / 4);
		int blockBytes = (alpha ? 16 : 8);
		byte[] output = new byte[bw * num * blockBytes];
		Parallel.For(0, num, (int by) =>
		{
			Span<byte> span = stackalloc byte[64];
			for (int i = 0; i < bw; i++)
			{
				for (int j = 0; j < 4; j++)
				{
					for (int k = 0; k < 4; k++)
					{
						int num2 = Math.Min(i * 4 + k, width - 1);
						int num3 = (Math.Min(by * 4 + j, height - 1) * width + num2) * 4;
						int num4 = (j * 4 + k) * 4;
						span[num4] = bgra[num3];
						span[num4 + 1] = bgra[num3 + 1];
						span[num4 + 2] = bgra[num3 + 2];
						span[num4 + 3] = bgra[num3 + 3];
					}
				}
				int num5 = (by * bw + i) * blockBytes;
				if (alpha)
				{
					EncodeAlpha(span, output.AsSpan(num5, 8));
					EncodeColour(span, output.AsSpan(num5 + 8, 8), fourColour: true);
				}
				else
				{
					EncodeColour(span, output.AsSpan(num5, 8), fourColour: true);
				}
			}
		});
		return output;
	}

	private static void EncodeColour(ReadOnlySpan<byte> px, Span<byte> dst, bool fourColour)
	{
		float num = 0f;
		float num2 = 0f;
		float num3 = 0f;
		for (int i = 0; i < 16; i++)
		{
			num3 += (float)(int)px[i * 4];
			num2 += (float)(int)px[i * 4 + 1];
			num += (float)(int)px[i * 4 + 2];
		}
		num /= 16f;
		num2 /= 16f;
		num3 /= 16f;
		float num4 = 0f;
		float num5 = 0f;
		float num6 = 0f;
		float num7 = 0f;
		float num8 = 0f;
		float num9 = 0f;
		for (int j = 0; j < 16; j++)
		{
			float num10 = (float)(int)px[j * 4 + 2] - num;
			float num11 = (float)(int)px[j * 4 + 1] - num2;
			float num12 = (float)(int)px[j * 4] - num3;
			num4 += num10 * num10;
			num5 += num10 * num11;
			num6 += num10 * num12;
			num7 += num11 * num11;
			num8 += num11 * num12;
			num9 += num12 * num12;
		}
		float num13 = 1f;
		float num14 = 1f;
		float num15 = 1f;
		for (int k = 0; k < 6; k++)
		{
			float num16 = num4 * num13 + num5 * num14 + num6 * num15;
			float num17 = num5 * num13 + num7 * num14 + num8 * num15;
			float num18 = num6 * num13 + num8 * num14 + num9 * num15;
			float num19 = MathF.Sqrt(num16 * num16 + num17 * num17 + num18 * num18);
			if (num19 < 1E-06f)
			{
				num13 = (num14 = (num15 = 0f));
				break;
			}
			num13 = num16 / num19;
			num14 = num17 / num19;
			num15 = num18 / num19;
		}
		float num20 = float.MaxValue;
		float num21 = float.MinValue;
		for (int l = 0; l < 16; l++)
		{
			float val = ((float)(int)px[l * 4 + 2] - num) * num13 + ((float)(int)px[l * 4 + 1] - num2) * num14 + ((float)(int)px[l * 4] - num3) * num15;
			num20 = Math.Min(num20, val);
			num21 = Math.Max(num21, val);
		}
		float num22 = (num21 - num20) / 32f;
		num20 += num22;
		num21 -= num22;
		ushort num23 = To565(num + num13 * num21, num2 + num14 * num21, num3 + num15 * num21);
		ushort num24 = To565(num + num13 * num20, num2 + num14 * num20, num3 + num15 * num20);
		if (num23 < num24)
		{
			ushort num25 = num24;
			num24 = num23;
			num23 = num25;
		}
		Span<int> span = stackalloc int[4];
		Span<int> span2 = stackalloc int[4];
		Span<int> span3 = stackalloc int[4];
		From565(num23, out span[0], out span2[0], out span3[0]);
		From565(num24, out span[1], out span2[1], out span3[1]);
		span[2] = (2 * span[0] + span[1]) / 3;
		span2[2] = (2 * span2[0] + span2[1]) / 3;
		span3[2] = (2 * span3[0] + span3[1]) / 3;
		span[3] = (span[0] + 2 * span[1]) / 3;
		span2[3] = (span2[0] + 2 * span2[1]) / 3;
		span3[3] = (span3[0] + 2 * span3[1]) / 3;
		uint num26 = 0u;
		if (num23 != num24)
		{
			for (int m = 0; m < 16; m++)
			{
				int num27 = 0;
				int num28 = int.MaxValue;
				for (int n = 0; n < 4; n++)
				{
					int num29 = px[m * 4 + 2] - span[n];
					int num30 = px[m * 4 + 1] - span2[n];
					int num31 = px[m * 4] - span3[n];
					int num32 = num29 * num29 * 3 + num30 * num30 * 4 + num31 * num31 * 2;
					if (num32 < num28)
					{
						num28 = num32;
						num27 = n;
					}
				}
				num26 |= (uint)(num27 << m * 2);
			}
		}
		dst[0] = (byte)num23;
		dst[1] = (byte)(num23 >> 8);
		dst[2] = (byte)num24;
		dst[3] = (byte)(num24 >> 8);
		dst[4] = (byte)num26;
		dst[5] = (byte)(num26 >> 8);
		dst[6] = (byte)(num26 >> 16);
		dst[7] = (byte)(num26 >> 24);
	}

	public static byte[] EncodeBc5(byte[] bgra, int width, int height)
	{
		int bw = Math.Max(1, (width + 3) / 4);
		int num = Math.Max(1, (height + 3) / 4);
		byte[] output = new byte[bw * num * 16];
		Parallel.For(0, num, (int by) =>
		{
			Span<byte> span = stackalloc byte[64];
			for (int i = 0; i < bw; i++)
			{
				for (int j = 0; j < 2; j++)
				{
					for (int k = 0; k < 4; k++)
					{
						for (int l = 0; l < 4; l++)
						{
							int num2 = Math.Min(i * 4 + l, width - 1);
							int num3 = Math.Min(by * 4 + k, height - 1);
							span[(k * 4 + l) * 4 + 3] = bgra[(num3 * width + num2) * 4 + ((j != 0) ? 1 : 2)];
						}
					}
					EncodeAlpha(span, output.AsSpan((by * bw + i) * 16 + j * 8, 8));
				}
			}
		});
		return output;
	}

	private static void EncodeAlpha(ReadOnlySpan<byte> px, Span<byte> dst)
	{
		byte b = 0;
		byte b2 = byte.MaxValue;
		for (int i = 0; i < 16; i++)
		{
			byte b3 = px[i * 4 + 3];
			if (b3 > b)
			{
				b = b3;
			}
			if (b3 < b2)
			{
				b2 = b3;
			}
		}
		Span<int> span = stackalloc int[8];
		span[0] = b;
		span[1] = b2;
		if (b > b2)
		{
			for (int j = 1; j < 7; j++)
			{
				span[j + 1] = ((7 - j) * b + j * b2) / 7;
			}
		}
		else
		{
			for (int k = 2; k < 8; k++)
			{
				span[k] = b;
			}
		}
		ulong num = 0uL;
		for (int l = 0; l < 16; l++)
		{
			int num2 = px[l * 4 + 3];
			int num3 = 0;
			int num4 = int.MaxValue;
			for (int m = 0; m < 8; m++)
			{
				int num5 = Math.Abs(num2 - span[m]);
				if (num5 < num4)
				{
					num4 = num5;
					num3 = m;
				}
			}
			num |= (ulong)((long)num3 << l * 3);
		}
		dst[0] = b;
		dst[1] = b2;
		for (int n = 0; n < 6; n++)
		{
			dst[2 + n] = (byte)(num >> 8 * n);
		}
	}

	private static ushort To565(float r, float g, float b)
	{
		int num = Math.Clamp((int)MathF.Round(r * 31f / 255f), 0, 31);
		int num2 = Math.Clamp((int)MathF.Round(g * 63f / 255f), 0, 63);
		int num3 = Math.Clamp((int)MathF.Round(b * 31f / 255f), 0, 31);
		return (ushort)((num << 11) | (num2 << 5) | num3);
	}

	private static void From565(ushort c, out int r, out int g, out int b)
	{
		r = (c >> 11) & 0x1F;
		g = (c >> 5) & 0x3F;
		b = c & 0x1F;
		r = (r << 3) | (r >> 2);
		g = (g << 2) | (g >> 4);
		b = (b << 3) | (b >> 2);
	}
}
