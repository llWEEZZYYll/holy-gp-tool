using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CodeWalker.GameFiles;
using SharpDX;

namespace HolyGP.Clouds;

internal sealed class DomeMesh
{
	public readonly record struct Corner(Vector3 Pos, Vector2 Uv);

	public List<(Corner A, Corner B, Corner C)> Triangles { get; } = new List<(Corner, Corner, Corner)>();

	public string Notes { get; private set; } = "";

	public static DomeMesh Load(RpfFileEntry entry)
	{
		byte[] data = entry.File.ExtractFile(entry) ?? throw new InvalidDataException("Couldn't read " + entry.Name + " from the archive.");
		YdrFile ydrFile = new YdrFile(entry);
		ydrFile.Load(data, entry);
		return FromDrawable(ydrFile.Drawable, entry.Name);
	}

	public static DomeMesh FromDrawable(DrawableBase? drawable, string name)
	{
		DrawableModel[] obj = drawable?.AllModels ?? throw new InvalidDataException(name + " has no model in it.");
		DomeMesh domeMesh = new DomeMesh();
		List<string> list = new List<string>();
		DrawableModel[] array = obj;
		for (int i = 0; i < array.Length; i++)
		{
			DrawableGeometry[] array2 = array[i].Geometries ?? Array.Empty<DrawableGeometry>();
			foreach (DrawableGeometry drawableGeometry in array2)
			{
				VertexData vd = drawableGeometry.VertexData;
				VertexDeclaration info = vd?.Info;
				ushort[] array3 = drawableGeometry.IndexBuffer?.Indices;
				VertexComponentType uvType;
				if (vd != null && info != null && array3 != null)
				{
					uvType = info.GetComponentType(6);
					list.Add($"{vd.VertexCount} corners, {array3.Length / 3} triangles, stride {info.Stride}, flags {info.Flags:x}, uv {uvType}");
					for (int k = 0; k + 2 < array3.Length; k += 3)
					{
						int v = array3[k];
						int v2 = array3[k + 1];
						int v3 = array3[k + 2];
						domeMesh.Triangles.Add((new Corner(vd.GetVector3(v, 0), Uv(v)), new Corner(vd.GetVector3(v2, 0), Uv(v2)), new Corner(vd.GetVector3(v3, 0), Uv(v3))));
					}
				}
				Vector2 Uv(int num2)
				{
					int num = num2 * info.Stride + info.GetComponentOffset(6);
					if (uvType == VertexComponentType.Half2)
					{
						return new Vector2((float)BitConverter.ToHalf(vd.VertexBytes, num), (float)BitConverter.ToHalf(vd.VertexBytes, num + 2));
					}
					return vd.GetVector2(num2, 6);
				}
			}
		}
		if (domeMesh.Triangles.Count == 0)
		{
			throw new InvalidDataException(name + " has no triangles that could be read.");
		}
		domeMesh.Notes = string.Join("; ", list);
		return domeMesh;
	}

	public byte[] SkyView(byte[] tex, int tw, int th, int w, int h)
	{
		int count = Triangles.Count;
		double[] array = new double[count * 9];
		double[] array2 = new double[count * 6];
		List<int>[] array3 = new List<int>[1296];
		for (int i = 0; i < array3.Length; i++)
		{
			array3[i] = new List<int>();
		}
		for (int j = 0; j < count; j++)
		{
			(Corner A, Corner B, Corner C) tuple = Triangles[j];
			Corner item = tuple.A;
			Corner item2 = tuple.B;
			Corner item3 = tuple.C;
			Corner[] array4 = new Corner[3] { item, item2, item3 };
			for (int k = 0; k < 3; k++)
			{
				array[j * 9 + k * 3] = array4[k].Pos.X;
				array[j * 9 + k * 3 + 1] = array4[k].Pos.Y;
				array[j * 9 + k * 3 + 2] = array4[k].Pos.Z;
				array2[j * 6 + k * 2] = array4[k].Uv.X;
				array2[j * 6 + k * 2 + 1] = array4[k].Uv.Y;
			}
			double num = Az(item.Pos);
			double num2 = num;
			double num3 = num;
			double num4 = El(item.Pos);
			double num5 = num4;
			Corner[] array5 = new Corner[2] { item2, item3 };
			for (int l = 0; l < array5.Length; l++)
			{
				Corner corner = array5[l];
				double num6 = Az(corner.Pos) - num;
				num6 -= 360.0 * Math.Round(num6 / 360.0);
				num2 = Math.Min(num2, num + num6);
				num3 = Math.Max(num3, num + num6);
				num4 = Math.Min(num4, El(corner.Pos));
				num5 = Math.Max(num5, El(corner.Pos));
			}
			bool flag = num3 - num2 > 170.0;
			if (flag)
			{
				num5 = 90.0;
			}
			int num7 = ((!flag) ? ((int)Math.Floor((num2 - 2.0) / 5.0)) : 0);
			int num8 = (flag ? 71 : ((int)Math.Floor((num3 + 2.0) / 5.0)));
			int num9 = Math.Clamp((int)Math.Floor((num4 - 2.0) / 5.0), 0, 17);
			int num10 = Math.Clamp((int)Math.Floor((num5 + 2.0) / 5.0), 0, 17);
			for (int m = num7; m <= num8; m++)
			{
				for (int n = num9; n <= num10; n++)
				{
					array3[(m % 72 + 72) % 72 * 18 + n].Add(j);
				}
			}
		}
		byte[] array6 = new byte[w * h * 4];
		for (int num11 = 0; num11 < h; num11++)
		{
			double num12 = 90.0 * (1.0 - ((double)num11 + 0.5) / (double)h);
			double num13 = num12 / 90.0;
			byte b = (byte)(255.0 - 95.0 * num13);
			byte b2 = (byte)(205.0 - 120.0 * num13);
			byte b3 = (byte)(160.0 - 125.0 * num13);
			double num14 = Math.Cos(num12 * Math.PI / 180.0);
			double num15 = Math.Sin(num12 * Math.PI / 180.0);
			int num16 = Math.Clamp((int)Math.Floor(num12 / 5.0), 0, 17);
			for (int num17 = 0; num17 < w; num17++)
			{
				double num18 = -360.0 * ((double)num17 + 0.5) / (double)w;
				double num19 = num14 * Math.Cos(num18 * Math.PI / 180.0);
				double num20 = num14 * Math.Sin(num18 * Math.PI / 180.0);
				double num21 = num15;
				int num22 = ((int)Math.Floor(num18 / 5.0) % 72 + 72) % 72;
				double num23 = double.MaxValue;
				double num24 = 0.0;
				double num25 = 0.0;
				bool flag2 = false;
				foreach (int item4 in array3[num22 * 18 + num16])
				{
					int num26 = item4 * 9;
					double num27 = array[num26 + 3] - array[num26];
					double num28 = array[num26 + 4] - array[num26 + 1];
					double num29 = array[num26 + 5] - array[num26 + 2];
					double num30 = array[num26 + 6] - array[num26];
					double num31 = array[num26 + 7] - array[num26 + 1];
					double num32 = array[num26 + 8] - array[num26 + 2];
					double num33 = num20 * num32 - num21 * num31;
					double num34 = num21 * num30 - num19 * num32;
					double num35 = num19 * num31 - num20 * num30;
					double num36 = num27 * num33 + num28 * num34 + num29 * num35;
					if (Math.Abs(num36) < 1E-12)
					{
						continue;
					}
					double num37 = 1.0 / num36;
					double num38 = 0.0 - array[num26];
					double num39 = 0.0 - array[num26 + 1];
					double num40 = 0.0 - array[num26 + 2];
					double num41 = (num38 * num33 + num39 * num34 + num40 * num35) * num37;
					if (num41 < -1E-06 || num41 > 1.000001)
					{
						continue;
					}
					double num42 = num39 * num29 - num40 * num28;
					double num43 = num40 * num27 - num38 * num29;
					double num44 = num38 * num28 - num39 * num27;
					double num45 = (num19 * num42 + num20 * num43 + num21 * num44) * num37;
					if (!(num45 < -1E-06) && !(num41 + num45 > 1.000001))
					{
						double num46 = (num30 * num42 + num31 * num43 + num32 * num44) * num37;
						if (!(num46 <= 0.0) && !(num46 >= num23))
						{
							num23 = num46;
							flag2 = true;
							int num47 = item4 * 6;
							num24 = array2[num47] + num41 * (array2[num47 + 2] - array2[num47]) + num45 * (array2[num47 + 4] - array2[num47]);
							num25 = array2[num47 + 1] + num41 * (array2[num47 + 3] - array2[num47 + 1]) + num45 * (array2[num47 + 5] - array2[num47 + 1]);
						}
					}
				}
				int num48 = (num11 * w + num17) * 4;
				double num49 = (int)b;
				double num50 = (int)b2;
				double num51 = (int)b3;
				if (flag2)
				{
					double num52 = (num24 - Math.Floor(num24)) * (double)tw - 0.5;
					double num53 = (num25 - Math.Floor(num25)) * (double)th - 0.5;
					int num54 = (int)Math.Floor(num52);
					int num55 = (int)Math.Floor(num53);
					double num56 = num52 - (double)num54;
					double num57 = num53 - (double)num55;
					double num58 = 0.0;
					double num59 = 0.0;
					double num60 = 0.0;
					double num61 = 0.0;
					for (int num62 = 0; num62 < 4; num62++)
					{
						int num63 = ((num54 + (num62 & 1)) % tw + tw) % tw;
						int num64 = Math.Clamp(num55 + (num62 >> 1), 0, th - 1);
						double num65 = (((num62 & 1) == 1) ? num56 : (1.0 - num56)) * ((num62 >> 1 == 1) ? num57 : (1.0 - num57));
						int num66 = (num64 * tw + num63) * 4;
						num58 += (double)(int)tex[num66] * num65;
						num59 += (double)(int)tex[num66 + 1] * num65;
						num60 += (double)(int)tex[num66 + 2] * num65;
						num61 += (double)(int)tex[num66 + 3] * num65;
					}
					double num67 = num61 / 255.0;
					num49 = num49 * (1.0 - num67) + num58 * num67;
					num50 = num50 * (1.0 - num67) + num59 * num67;
					num51 = num51 * (1.0 - num67) + num60 * num67;
				}
				array6[num48] = (byte)Math.Clamp(num49, 0.0, 255.0);
				array6[num48 + 1] = (byte)Math.Clamp(num50, 0.0, 255.0);
				array6[num48 + 2] = (byte)Math.Clamp(num51, 0.0, 255.0);
				array6[num48 + 3] = byte.MaxValue;
			}
		}
		return array6;
		static double Az(Vector3 p)
		{
			return Math.Atan2(p.Y, p.X) * 180.0 / Math.PI;
		}
		static double El(Vector3 p)
		{
			return Math.Atan2(p.Z, Math.Sqrt(p.X * p.X + p.Y * p.Y)) * 180.0 / Math.PI;
		}
	}

	public double DegreesPerCopy()
	{
		List<double> list = new List<double>();
		foreach (var triangle in Triangles)
		{
			Corner item = triangle.A;
			Corner item2 = triangle.B;
			Corner item3 = triangle.C;
			(Corner, Corner)[] array = new (Corner, Corner)[3]
			{
				(item, item2),
				(item2, item3),
				(item3, item)
			};
			for (int i = 0; i < array.Length; i++)
			{
				(Corner, Corner) tuple = array[i];
				Corner item4 = tuple.Item1;
				Corner item5 = tuple.Item2;
				double num = Math.Abs(item4.Uv.X - item5.Uv.X);
				if (!(num < 0.001))
				{
					double num2 = Math.Abs(Math.Atan2(item4.Pos.Y, item4.Pos.X) - Math.Atan2(item5.Pos.Y, item5.Pos.X)) * 180.0 / Math.PI % 360.0;
					list.Add(Math.Min(num2, 360.0 - num2) / num);
				}
			}
		}
		if (list.Count == 0)
		{
			return 360.0;
		}
		list.Sort();
		return Math.Clamp(list[list.Count / 2], 1.0, 360.0);
	}

	public double[] HeightOfRows(int rows)
	{
		SortedDictionary<int, (double, int)> sortedDictionary = new SortedDictionary<int, (double, int)>();
		foreach (var triangle in Triangles)
		{
			Corner item = triangle.A;
			Corner item2 = triangle.B;
			Corner item3 = triangle.C;
			Corner[] array = new Corner[3] { item, item2, item3 };
			for (int i = 0; i < array.Length; i++)
			{
				Corner corner = array[i];
				int key = (int)Math.Round(corner.Uv.Y * 2000f);
				double num = Math.Atan2(corner.Pos.Z, Math.Sqrt(corner.Pos.X * corner.Pos.X + corner.Pos.Y * corner.Pos.Y));
				sortedDictionary[key] = (sortedDictionary.TryGetValue(key, out var value) ? (value.Item1 + num, value.Item2 + 1) : (num, 1));
			}
		}
		double[] array2 = sortedDictionary.Keys.Select((int k) => (double)k / 2000.0).ToArray();
		double[] array3 = sortedDictionary.Values.Select(((double Sum, int N) r) => r.Sum / (double)r.N).ToArray();
		double[] array4 = new double[rows];
		for (int num2 = 0; num2 < rows; num2++)
		{
			double num3 = ((double)num2 + 0.5) / (double)rows;
			int num4 = Array.BinarySearch(array2, num3);
			if (num4 < 0)
			{
				num4 = ~num4;
			}
			if (num4 <= 0)
			{
				array4[num2] = array3[0];
			}
			else if (num4 >= array2.Length)
			{
				array4[num2] = array3[^1];
			}
			else
			{
				array4[num2] = array3[num4 - 1] + (array3[num4] - array3[num4 - 1]) * (num3 - array2[num4 - 1]) / Math.Max(1E-09, array2[num4] - array2[num4 - 1]);
			}
		}
		return array4;
	}
}
