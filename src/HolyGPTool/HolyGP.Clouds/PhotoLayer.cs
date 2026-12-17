using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CodeWalker.GameFiles;
using HolyGP.Textures;

namespace HolyGP.Clouds;

internal static class PhotoLayer
{
	public sealed record Model(RpfFileEntry Entry, string Texture, int Width, int Height, string Format);

	public static Model? Find(string archive)
	{
		foreach (RpfFileEntry item in from e in CloudRpf.Files(CloudRpf.Scan(archive))
			where e.NameLower.EndsWith(".ydr") && CloudRpf.KindOf(e.Name) == "hat"
			select e)
		{
			try
			{
				byte[] array = item.File.ExtractFile(item);
				if (array == null)
				{
					continue;
				}
				YdrFile ydrFile = new YdrFile(item);
				ydrFile.Load(array, item);
				Drawable drawable = ydrFile.Drawable;
				Texture[] array2 = drawable?.ShaderGroup?.TextureDictionary?.Textures?.data_items;
				if (drawable == null || array2 == null || array2.Length <= 0)
				{
					continue;
				}
				ShaderFX[] array3 = drawable.ShaderGroup.Shaders?.data_items ?? Array.Empty<ShaderFX>();
				for (int num = 0; num < array3.Length; num++)
				{
					ShaderParametersBlock parametersList = array3[num].ParametersList;
					if (parametersList?.Parameters == null || parametersList.Hashes == null)
					{
						continue;
					}
					for (int num2 = 0; num2 < parametersList.Parameters.Length && num2 < parametersList.Hashes.Length; num2++)
					{
						if (!parametersList.Hashes[num2].ToString().Equals("diffusesampler", StringComparison.OrdinalIgnoreCase))
						{
							continue;
						}
						object data = parametersList.Parameters[num2].Data;
						TextureBase tb = data as TextureBase;
						if (tb != null)
						{
							Texture texture = array2.FirstOrDefault((Texture x) => x.Name.Equals(tb.Name, StringComparison.OrdinalIgnoreCase));
							if (texture != null)
							{
								return new Model(item, texture.Name, texture.Width, texture.Height, TextureDoc.FormatName(texture.Format));
							}
						}
					}
				}
			}
			catch
			{
			}
		}
		return null;
	}

	public static List<object> Bases(string folder)
	{
		List<object> list = new List<object>();
		foreach (string item in Directory.GetFiles(folder, "*.rpf").OrderBy((string f) => f, StringComparer.OrdinalIgnoreCase))
		{
			try
			{
				if (CloudRpf.List(item).Any((CloudRpf.Item i) => i.Kind == "hat" && i.Name.EndsWith(".ydr", StringComparison.OrdinalIgnoreCase) && i.Size > 65536))
				{
					Model model = Find(item);
					if ((object)model != null)
					{
						list.Add(new
						{
							path = item,
							name = Path.GetFileNameWithoutExtension(item),
							model = model.Entry.Name,
							width = model.Width,
							height = model.Height,
							format = model.Format,
							canMake = CanMake(model.Format)
						});
					}
				}
			}
			catch
			{
			}
		}
		return list;
	}

	private static bool CanMake(string format)
	{
		if (format == "DXT5" || format == "A8R8G8B8")
		{
			return true;
		}
		return false;
	}

	public static object Info(string archive)
	{
		Model model = Find(archive);
		if (!(model == null))
		{
			return new
			{
				ok = true,
				found = true,
				model = model.Entry.Name,
				width = model.Width,
				height = model.Height,
				format = model.Format,
				canMake = CanMake(model.Format)
			};
		}
		return new
		{
			ok = true,
			found = false,
			model = (string)null,
			width = 0,
			height = 0,
			format = (string)null,
			canMake = false
		};
	}

	public static object Make(string pictureBase, byte[] png, string name, string destDir, string? with)
	{
		name = string.Concat(name.Trim().Split(Path.GetInvalidFileNameChars())).Trim().TrimEnd('.');
		if (name.Length == 0)
		{
			throw new ArgumentException("Give the cloud a name.");
		}
		if (Find(pictureBase) == null)
		{
			throw new InvalidDataException("That archive has no picture layer to build on. Pick one with a self-lit picture model (like cloudhat_cloudy_c in gg.2d or gsdf).");
		}
		Directory.CreateDirectory(destDir);
		string text = Path.Combine(destDir, name + ".rpf");
		int num = 2;
		while (File.Exists(text))
		{
			text = Path.Combine(destDir, $"{name} ({num}).rpf");
			num++;
		}
		string text2 = Path.Combine(Path.GetTempPath(), "holy-photolayer-" + Guid.NewGuid().ToString("N") + ".rpf");
		string text3 = Path.Combine(Path.GetTempPath(), "holy-photolayer-" + Guid.NewGuid().ToString("N") + ".png");
		try
		{
			File.Copy(pictureBase, text2);
			File.WriteAllBytes(text3, png);
			Model model = Find(text2);
			TextureDoc textureDoc = TextureDoc.LoadFromArchive(model.Entry);
			textureDoc.Replace(model.Texture, text3, TextureDoc.ImportFormat.SameAsOriginal, matchSize: true);
			textureDoc.SaveToArchive();
			List<string> list = CloudRpf.Verify(text2);
			if (list != null && list.Count > 0)
			{
				throw new InvalidDataException("The photo cloud didn't come out sound (" + string.Join("; ", list.Take(3)) + "), so it wasn't kept.");
			}
			if (string.IsNullOrEmpty(with))
			{
				File.Copy(text2, text);
			}
			else
			{
				File.Copy(with, text);
				string path = Find(text2).Entry.Path;
				CloudRpf.Take(text2, new _003C_003Ez__ReadOnlySingleElementList<string>(path), text);
			}
			return new
			{
				ok = true,
				path = text,
				model = model.Entry.Name,
				width = model.Width,
				height = model.Height,
				format = model.Format,
				with = with
			};
		}
		catch
		{
			try
			{
				File.Delete(text);
			}
			catch
			{
			}
			throw;
		}
		finally
		{
			try
			{
				File.Delete(text2);
			}
			catch
			{
			}
			try
			{
				File.Delete(text3);
			}
			catch
			{
			}
		}
	}
}
