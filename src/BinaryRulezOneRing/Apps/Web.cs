using System;
using System.IO;
using System.Net;
using System.Text;

namespace BinaryRulezOneRing.Apps
{
    internal static class Web
    {
        public static string GetText(string url) => Encoding.UTF8.GetString(GetBytes(url));

        public static byte[] GetBytes(string url)
        {
            using (var response = Open(url))
            using (var input = response.GetResponseStream())
            using (var output = new MemoryStream())
            {
                input.CopyTo(output);
                return output.ToArray();
            }
        }

        /// <param name="progress">Receives the share already downloaded, from 0 to 1.</param>
        public static void Download(string url, string path, Action<float> progress = null)
        {
            using (var response = Open(url))
            using (var input = response.GetResponseStream())
            using (var output = File.Create(path))
            {
                var buffer = new byte[81920];
                long done = 0;
                for (int read; (read = input.Read(buffer, 0, buffer.Length)) > 0;)
                {
                    output.Write(buffer, 0, read);
                    done += read;
                    if (response.ContentLength > 0) progress?.Invoke(Math.Min(1f, (float)done / response.ContentLength));
                }
                if (response.ContentLength > 0 && done != response.ContentLength) throw new IOException("The download was cut off.");
            }
        }

        /// <summary>Where a page redirects to, or null. Unlike the API of GitHub, this has no hourly limit.</summary>
        public static string RedirectOf(string url)
        {
            using (var response = Open(url, follow: false)) return response.Headers[HttpResponseHeader.Location];
        }

        public static bool IsNotFound(Exception ex) => ex is WebException web && (web.Response as HttpWebResponse)?.StatusCode == HttpStatusCode.NotFound;

        private static HttpWebResponse Open(string url, bool follow = true)
        {
            var request = (HttpWebRequest)WebRequest.Create(url);
            request.UserAgent = AppInfo.Name + "/" + AppInfo.VersionText;
            request.AllowAutoRedirect = follow;
            request.Timeout = request.ReadWriteTimeout = 20000;
            return (HttpWebResponse)request.GetResponse();
        }
    }
}
