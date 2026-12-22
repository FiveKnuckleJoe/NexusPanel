using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading;
using System.Xml;

namespace NexusPanel
{
    internal static class TechNews
    {
        internal sealed class Headline
        {
            public readonly string Title, Source;
            public readonly DateTime PublishedUtc;
            public Headline(string title, string source, DateTime published)
            { Title = title; Source = source; PublishedUtc = published; }
        }
        static readonly string[] Feeds = {
            "https://tecnoblog.net/feed/",
            "https://news.google.com/rss/search?q=tecnologia%20when%3A1d&hl=pt-BR&gl=BR&ceid=BR%3Apt-419"
        };
        static readonly object Gate = new object();
        static readonly HashSet<string> Seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        static List<Headline> available = new List<Headline>();
        static Headline shown;
        static DateTime nextFetch = DateTime.MinValue, nextChange = DateTime.MinValue;
        static bool fetching, online;
        public static Headline Current
        {
            get { lock (Gate) return shown; }
        }
        public static string Status
        {
            get { lock (Gate) return fetching ? "Buscando notícias..." : online ? "Sem notícias recentes" : "Notícias indisponíveis"; }
        }
        public static void Refresh()
        {
            DateTime now = DateTime.UtcNow;
            lock (Gate)
            {
                if (shown != null && shown.PublishedUtc < now.AddDays(-3)) shown = null;
                if (now >= nextChange && available.Count > 0) Advance(now);
                if (fetching || now < nextFetch) return;
                fetching = true;
                nextFetch = now.AddMinutes(30);
            }
            ThreadPool.QueueUserWorkItem(delegate { Fetch(); });
        }
        static void Advance(DateTime now)
        {
            available.RemoveAll(n => n.PublishedUtc < now.AddDays(-3));
            if (available.Count == 0) { shown = null; return; }
            var unseen = available.Where(n => !Seen.Contains(n.Title) && (shown == null || !String.Equals(n.Title, shown.Title, StringComparison.OrdinalIgnoreCase))).ToList();
            if (unseen.Count == 0)
            {
                Seen.Clear();
                unseen = available.Where(n => shown == null || !String.Equals(n.Title, shown.Title, StringComparison.OrdinalIgnoreCase)).ToList();
            }
            shown = unseen.FirstOrDefault() ?? available[0];
            Seen.Add(shown.Title);
            nextChange = now.AddMinutes(30);
        }
        static void Fetch()
        {
            var found = new List<Headline>();
            bool success = false;
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                for (int i = 0; i < Feeds.Length; i++)
                {
                    try
                    {
                        found.AddRange(ReadFeed(Feeds[i], i == 0 ? "Tecnoblog" : "Google Notícias"));
                        success = true;
                    }
                    catch (Exception e) { Paths.WriteLog("Notícias RSS: " + e.Message); }
                }
            }
            finally
            {
                lock (Gate)
                {
                    online = success;
                    fetching = false;
                    DateTime now = DateTime.UtcNow;
                    if (found.Count > 0)
                    {
                        available = available.Concat(found)
                            .Where(n => n.PublishedUtc >= now.AddDays(-3) && n.PublishedUtc <= now.AddMinutes(10))
                            .OrderByDescending(n => n.PublishedUtc)
                            .GroupBy(n => n.Title, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).Take(100).ToList();
                        // Prefer today's headlines; use older ones only if today's queue is exhausted.
                    }
                    if (!success) nextFetch = now.AddMinutes(5);
                    if (shown == null || now >= nextChange)
                        Advance(now);
                }
            }
        }
        static string Clean(string text)
        {
            return Regex.Replace(WebUtility.HtmlDecode(text ?? ""), @"\s+", " ").Trim();
        }
        static List<Headline> ReadFeed(string url, string defaultSource)
        {
            var result = new List<Headline>();
            var request = (HttpWebRequest)WebRequest.Create(url);
            request.Timeout = 10000; request.ReadWriteTimeout = 10000;
            request.UserAgent = "NexusPanel/1.0.8 (RSS reader)";
            request.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            using (var response = request.GetResponse())
            using (var stream = response.GetResponseStream())
            using (var reader = XmlReader.Create(stream, new XmlReaderSettings {
                DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 16000000 }))
            {
                var xml = new XmlDocument(); xml.XmlResolver = null; xml.Load(reader);
                var nodes = xml.SelectNodes("/rss/channel/item");
                if (nodes == null || nodes.Count == 0) throw new FormatException("RSS sem itens");
                foreach (XmlNode node in nodes)
                {
                    var titleNode = node.SelectSingleNode("title"); var dateNode = node.SelectSingleNode("pubDate");
                    if (titleNode == null || dateNode == null) continue;
                    DateTimeOffset date;
                    if (!DateTimeOffset.TryParse(dateNode.InnerText, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out date)) continue;
                    string title = Clean(titleNode.InnerText);
                    var sourceNode = node.SelectSingleNode("source");
                    string source = sourceNode == null ? defaultSource : Clean(sourceNode.InnerText);
                    if (title.EndsWith(" - " + source, StringComparison.OrdinalIgnoreCase)) title = title.Substring(0, title.Length - source.Length - 3).Trim();
                    if (title.Length == 0) continue;
                    result.Add(new Headline(title, source, date.UtcDateTime));
                }
            }
            return result;
        }
    }
}
