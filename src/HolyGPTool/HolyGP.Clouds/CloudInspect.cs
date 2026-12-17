using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using CodeWalker.GameFiles;
using HolyGP.Textures;
using SharpDX;

namespace HolyGP.Clouds;

internal static class CloudInspect
{
	public static string Report(string archive)
	{
		StringBuilder stringBuilder = new StringBuilder();
		foreach (RpfFileEntry item in CloudRpf.Files(CloudRpf.Scan(archive)))
		{
			StringBuilder stringBuilder2 = stringBuilder;
			StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(5, 2, stringBuilder2);
			handler.AppendFormatted(item.Name);
			handler.AppendLiteral("  ");
			handler.AppendFormatted(item.GetFileSize() / 1024);
			handler.AppendLiteral(" KB");
			stringBuilder2.AppendLine(ref handler);
			try
			{
				if (item.NameLower.EndsWith(".ydr"))
				{
					Model(item, stringBuilder);
				}
				else if (item.NameLower.EndsWith(".ytd"))
				{
					Ytd(item, stringBuilder);
				}
			}
			catch (Exception ex)
			{
				stringBuilder.AppendLine("   couldn't read: " + ex.Message);
			}
		}
		return stringBuilder.ToString();
	}

	private static string H(MetaHash h)
	{
		string text = JenkIndex.TryGetString(h.Hash);
		if (text == null || text.Length <= 0)
		{
			return h.ToString();
		}
		return text;
	}

	private static void Model(RpfFileEntry e, StringBuilder sb)
	{
		byte[] data = e.File.ExtractFile(e) ?? throw new InvalidDataException("no data");
		YdrFile ydrFile = new YdrFile(e);
		ydrFile.Load(data, e);
		Drawable drawable = ydrFile.Drawable;
		if (drawable == null)
		{
			sb.AppendLine("   no drawable");
			return;
		}
		StringBuilder stringBuilder = sb;
		StringBuilder stringBuilder2 = stringBuilder;
		StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(15, 4, stringBuilder);
		handler.AppendLiteral("   lod dist ");
		handler.AppendFormatted(drawable.LodDistHigh);
		handler.AppendLiteral("/");
		handler.AppendFormatted(drawable.LodDistMed);
		handler.AppendLiteral("/");
		handler.AppendFormatted(drawable.LodDistLow);
		handler.AppendLiteral("/");
		handler.AppendFormatted(drawable.LodDistVlow);
		stringBuilder2.AppendLine(ref handler);
		int num = 0;
		DrawableModel[] array = drawable.AllModels ?? Array.Empty<DrawableModel>();
		for (int i = 0; i < array.Length; i++)
		{
			DrawableGeometry[] array2 = array[i].Geometries ?? Array.Empty<DrawableGeometry>();
			foreach (DrawableGeometry drawableGeometry in array2)
			{
				VertexData vertexData = drawableGeometry.VertexData;
				if (vertexData == null)
				{
					continue;
				}
				System.Numerics.Vector3 value = new System.Numerics.Vector3(float.MaxValue);
				System.Numerics.Vector3 value2 = new System.Numerics.Vector3(float.MinValue);
				for (int k = 0; k < vertexData.VertexCount; k++)
				{
					SharpDX.Vector3 vector = vertexData.GetVector3(k, 0);
					System.Numerics.Vector3 value3 = new System.Numerics.Vector3(vector.X, vector.Y, vector.Z);
					value = System.Numerics.Vector3.Min(value, value3);
					value2 = System.Numerics.Vector3.Max(value2, value3);
				}
				stringBuilder = sb;
				StringBuilder stringBuilder3 = stringBuilder;
				handler = new StringBuilder.AppendInterpolatedStringHandler(68, 6, stringBuilder);
				handler.AppendLiteral("   geometry ");
				handler.AppendFormatted(num++);
				handler.AppendLiteral(": ");
				handler.AppendFormatted(vertexData.VertexCount);
				handler.AppendLiteral(" corners, ");
				handler.AppendFormatted((drawableGeometry.IndexBuffer?.Indices?.Length).GetValueOrDefault() / 3);
				handler.AppendLiteral(" triangles, shader #");
				handler.AppendFormatted(drawableGeometry.ShaderID);
				handler.AppendLiteral(", vertex flags ");
				handler.AppendFormatted(vertexData.Info?.Flags, "x");
				handler.AppendLiteral(", stride ");
				handler.AppendFormatted(vertexData.Info?.Stride);
				stringBuilder3.AppendLine(ref handler);
				stringBuilder = sb;
				StringBuilder stringBuilder4 = stringBuilder;
				handler = new StringBuilder.AppendInterpolatedStringHandler(27, 5, stringBuilder);
				handler.AppendLiteral("      size ");
				handler.AppendFormatted(value2.X - value.X, "0");
				handler.AppendLiteral(" x ");
				handler.AppendFormatted(value2.Y - value.Y, "0");
				handler.AppendLiteral(" x ");
				handler.AppendFormatted(value2.Z - value.Z, "0");
				handler.AppendLiteral("  (z ");
				handler.AppendFormatted(value.Z, "0");
				handler.AppendLiteral(" to ");
				handler.AppendFormatted(value2.Z, "0");
				handler.AppendLiteral(")");
				stringBuilder4.AppendLine(ref handler);
				if (!e.NameLower.Contains("cloudy_c") && !e.NameLower.Contains("rain_a"))
				{
					continue;
				}
				List<DomeMesh.Corner> source = DomeMesh.FromDrawable(drawable, e.Name).Triangles.SelectMany(((DomeMesh.Corner A, DomeMesh.Corner B, DomeMesh.Corner C) t) => new DomeMesh.Corner[3] { t.A, t.B, t.C }).ToList();
				stringBuilder = sb;
				StringBuilder stringBuilder5 = stringBuilder;
				handler = new StringBuilder.AppendInterpolatedStringHandler(19, 4, stringBuilder);
				handler.AppendLiteral("      uv u ");
				handler.AppendFormatted(source.Min((DomeMesh.Corner c) => c.Uv.X), "0.###");
				handler.AppendLiteral("..");
				handler.AppendFormatted(source.Max((DomeMesh.Corner c) => c.Uv.X), "0.###");
				handler.AppendLiteral("  v ");
				handler.AppendFormatted(source.Min((DomeMesh.Corner c) => c.Uv.Y), "0.###");
				handler.AppendLiteral("..");
				handler.AppendFormatted(source.Max((DomeMesh.Corner c) => c.Uv.Y), "0.###");
				stringBuilder5.AppendLine(ref handler);
				foreach (IGrouping<float, DomeMesh.Corner> item in (from c in source
					group c by MathF.Round(c.Pos.Z, 2) into g
					orderby g.Key
					select g).Take(30))
				{
					float value4 = item.Average((DomeMesh.Corner c) => MathF.Sqrt(c.Pos.X * c.Pos.X + c.Pos.Y * c.Pos.Y));
					stringBuilder = sb;
					StringBuilder stringBuilder6 = stringBuilder;
					handler = new StringBuilder.AppendInterpolatedStringHandler(29, 6, stringBuilder);
					handler.AppendLiteral("      z ");
					handler.AppendFormatted(item.Key, "0.00");
					handler.AppendLiteral(": radius ");
					handler.AppendFormatted(value4, "0.00");
					handler.AppendLiteral(", v ");
					handler.AppendFormatted(item.Min((DomeMesh.Corner c) => c.Uv.Y), "0.###");
					handler.AppendLiteral("..");
					handler.AppendFormatted(item.Max((DomeMesh.Corner c) => c.Uv.Y), "0.###");
					handler.AppendLiteral(", u ");
					handler.AppendFormatted(item.Min((DomeMesh.Corner c) => c.Uv.X), "0.###");
					handler.AppendLiteral("..");
					handler.AppendFormatted(item.Max((DomeMesh.Corner c) => c.Uv.X), "0.###");
					stringBuilder6.AppendLine(ref handler);
				}
			}
		}
		ShaderFX[] array3 = drawable.ShaderGroup?.Shaders?.data_items ?? Array.Empty<ShaderFX>();
		for (int num2 = 0; num2 < array3.Length; num2++)
		{
			ShaderFX shaderFX = array3[num2];
			stringBuilder = sb;
			StringBuilder stringBuilder7 = stringBuilder;
			handler = new StringBuilder.AppendInterpolatedStringHandler(16, 3, stringBuilder);
			handler.AppendLiteral("   shader #");
			handler.AppendFormatted(num2);
			handler.AppendLiteral(": ");
			handler.AppendFormatted(H(shaderFX.Name));
			handler.AppendLiteral(" (");
			handler.AppendFormatted(H(shaderFX.FileName));
			handler.AppendLiteral(")");
			stringBuilder7.AppendLine(ref handler);
			ShaderParametersBlock parametersList = shaderFX.ParametersList;
			if (parametersList?.Parameters == null)
			{
				continue;
			}
			for (int num3 = 0; num3 < parametersList.Parameters.Length; num3++)
			{
				string value5 = ((parametersList.Hashes != null && num3 < parametersList.Hashes.Length) ? parametersList.Hashes[num3].ToString() : "?");
				ShaderParameter shaderParameter = parametersList.Parameters[num3];
				if (shaderParameter.Data is TextureBase textureBase)
				{
					stringBuilder = sb;
					StringBuilder stringBuilder8 = stringBuilder;
					handler = new StringBuilder.AppendInterpolatedStringHandler(17, 2, stringBuilder);
					handler.AppendLiteral("      ");
					handler.AppendFormatted(value5);
					handler.AppendLiteral(" = texture ");
					handler.AppendFormatted(textureBase.Name);
					stringBuilder8.AppendLine(ref handler);
				}
				else if (shaderParameter.Data is SharpDX.Vector4[] source2)
				{
					stringBuilder = sb;
					StringBuilder stringBuilder9 = stringBuilder;
					handler = new StringBuilder.AppendInterpolatedStringHandler(9, 2, stringBuilder);
					handler.AppendLiteral("      ");
					handler.AppendFormatted(value5);
					handler.AppendLiteral(" = ");
					handler.AppendFormatted(string.Join(" | ", source2.Select((SharpDX.Vector4 v) => $"{v.X:0.###},{v.Y:0.###},{v.Z:0.###},{v.W:0.###}")));
					stringBuilder9.AppendLine(ref handler);
				}
			}
		}
		Texture[] array4 = drawable.ShaderGroup?.TextureDictionary?.Textures?.data_items;
		if (array4 != null && array4.Length > 0)
		{
			Texture[] array5 = array4;
			foreach (Texture texture in array5)
			{
				stringBuilder = sb;
				StringBuilder stringBuilder10 = stringBuilder;
				handler = new StringBuilder.AppendInterpolatedStringHandler(28, 5, stringBuilder);
				handler.AppendLiteral("   packed texture: ");
				handler.AppendFormatted(texture.Name);
				handler.AppendLiteral(" ");
				handler.AppendFormatted(texture.Width);
				handler.AppendLiteral("x");
				handler.AppendFormatted(texture.Height);
				handler.AppendLiteral(" ");
				handler.AppendFormatted(TextureDoc.FormatName(texture.Format));
				handler.AppendLiteral(" ");
				handler.AppendFormatted(texture.Levels);
				handler.AppendLiteral(" mips");
				stringBuilder10.AppendLine(ref handler);
			}
		}
	}

	private static void Ytd(RpfFileEntry e, StringBuilder sb)
	{
		foreach (Texture texture in TextureDoc.LoadFromArchive(e).Textures)
		{
			StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(21, 5, sb);
			handler.AppendLiteral("   texture: ");
			handler.AppendFormatted(texture.Name);
			handler.AppendLiteral(" ");
			handler.AppendFormatted(texture.Width);
			handler.AppendLiteral("x");
			handler.AppendFormatted(texture.Height);
			handler.AppendLiteral(" ");
			handler.AppendFormatted(TextureDoc.FormatName(texture.Format));
			handler.AppendLiteral(" ");
			handler.AppendFormatted(texture.Levels);
			handler.AppendLiteral(" mips");
			sb.AppendLine(ref handler);
		}
	}
}
