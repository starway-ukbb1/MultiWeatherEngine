using System.IO;
using System.Reflection;

namespace MultiWeatherEngine;

internal static class MweResources
{
	public static byte[] Read(string name)
	{
		try
		{
			using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
			{
				if (s == null) return null;
				byte[] b = new byte[s.Length];
				int off = 0;
				while (off < b.Length)
				{
					int n = s.Read(b, off, b.Length - off);
					if (n <= 0) break;
					off += n;
				}
				return off == b.Length ? b : null;
			}
		}
		catch
		{
			return null;
		}
	}
}
