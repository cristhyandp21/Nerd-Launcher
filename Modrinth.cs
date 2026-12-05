using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

internal sealed class PackRelease
{
    internal string Id, Number, Channel, Address, Hash;
    internal string[] Games, Loaders;
    internal long Size;
    public override string ToString() { return Number + "  ·  " + Channel + "  ·  " + string.Join(", ", Loaders); }
}

internal static class ModrinthCatalog
{
    internal static byte[] Read(string root, string address, int limit, out DateTime? cached)
    {
        cached = null;
        string key;
        using (var sha = SHA256.Create())
            key = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(address))).Replace("-", "");
        string dir = Path.Combine(root, "catalog", "modrinth");
        string path = Path.Combine(dir, key + ".json");
        byte[] bytes;
        try { bytes = Vanilla.Fetch(address, new[] { "api.modrinth.com" }, limit); }
        catch (WebException)
        {
            var entry = new FileInfo(path);
            if (!entry.Exists || entry.Length > limit) throw;
            cached = entry.LastWriteTime;
            return File.ReadAllBytes(path);
        }
        // Cache errors must not hide a successful response.
        try
        {
            Directory.CreateDirectory(dir);
            var temp = path + "." + Guid.NewGuid().ToString("N") + ".part";
            try
            {
                File.WriteAllBytes(temp, bytes);
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
            // The directory is private to this cache. Bound it by the most recent requests.
            foreach (var old in new DirectoryInfo(dir).GetFiles("*.json").OrderByDescending(f => f.LastWriteTimeUtc).Skip(40))
                old.Delete();
        }
        catch (UnauthorizedAccessException) { }
        catch (IOException) { }
        return bytes;
    }

    internal static PackRelease[] Versions(string root, string project, out DateTime? cached)
    {
        var bytes = Read(root, "https://api.modrinth.com/v2/project/" + project + "/version?include_changelog=false", 8 * 1024 * 1024, out cached);
        var serializer = new JavaScriptSerializer { MaxJsonLength = 8 * 1024 * 1024, RecursionLimit = 32 };
        var items = serializer.DeserializeObject(Encoding.UTF8.GetString(bytes)) as object[];
        if (items == null) throw new InvalidDataException("Resposta de versões inválida.");
        var output = new List<PackRelease>();
        foreach (var raw in items)
        {
            var item = Vanilla.Object(raw);
            if (Vanilla.Field(item, "project_id") != project) continue;
            var id = Vanilla.Field(item, "id");
            if (!Regex.IsMatch(id, @"\A[A-Za-z0-9]{8}\z")) continue;
            var file = ((object[])item["files"]).Select(Vanilla.Object)
                .Where(f => Vanilla.Field(f, "filename").EndsWith(".mrpack", StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(f => f.ContainsKey("primary") && object.Equals(f["primary"], true)).FirstOrDefault();
            if (file == null) continue;
            var hash = Vanilla.Field(Vanilla.Object(file["hashes"]), "sha512");
            long size = Convert.ToInt64(file["size"], CultureInfo.InvariantCulture);
            Uri uri;
            if (!Regex.IsMatch(hash, @"\A[a-fA-F0-9]{128}\z") || size <= 0 || size > 1024L * 1024 * 1024 ||
                !Uri.TryCreate(Vanilla.Field(file, "url"), UriKind.Absolute, out uri) || uri.Scheme != "https" || uri.Host != "cdn.modrinth.com" ||
                !uri.IsDefaultPort || uri.UserInfo.Length != 0 || !uri.AbsolutePath.StartsWith("/data/" + project + "/", StringComparison.Ordinal)) continue;
            output.Add(new PackRelease { Id = id, Address = uri.AbsoluteUri, Hash = hash.ToLowerInvariant(), Number = Vanilla.Field(item, "version_number"),
                Channel = Vanilla.Field(item, "version_type"), Size = size, Games = ((object[])item["game_versions"]).OfType<string>().ToArray(),
                Loaders = ((object[])item["loaders"]).OfType<string>().ToArray() });
        }
        return output.ToArray();
    }
}

internal static partial class Vanilla
{
    internal static string SavePack(string root, Pack pack, PackRelease release, Action<string> report, CancellationToken token)
    {
        var dir = Path.Combine(root, "downloads", "modrinth");
        Directory.CreateDirectory(dir);
        var label = Regex.Replace(pack.Title + "-" + release.Number, @"[^a-zA-Z0-9_.-]+", "-").Trim('.', '-');
        if (label.Length > 70) label = label.Substring(0, 70);
        var path = Path.Combine(dir, "Modrinth-" + label + "-" + release.Id + ".mrpack");
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".part";
        try
        {
            if (File.Exists(path) && new FileInfo(path).Length == release.Size)
            {
                using (var file = File.OpenRead(path))
                using (var sha = SHA512.Create()) if (Hex(sha.ComputeHash(file)) == release.Hash) return path;
            }
            int lastPercent = -1;
            token.ThrowIfCancellationRequested();
            using (var response = Request(release.Address, new[] { "cdn.modrinth.com" }))
            using (var input = response.GetResponseStream())
            using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var sha = SHA512.Create())
            {
                var buffer = new byte[65536];
                long received = 0;
                int read;
                while ((read = input.Read(buffer, 0, buffer.Length)) != 0)
                {
                    token.ThrowIfCancellationRequested();
                    received += read;
                    if (received > release.Size) throw new InvalidDataException("O pacote é maior que o declarado pelo Modrinth.");
                    file.Write(buffer, 0, read);
                    sha.TransformBlock(buffer, 0, read, buffer, 0);
                    int percent = (int)(received * 100 / release.Size);
                    if (percent >= lastPercent + 5) { report("Baixando " + pack.Title + " · " + percent + "%"); lastPercent = percent; }
                }
                sha.TransformFinalBlock(new byte[0], 0, 0);
                if (received != release.Size || Hex(sha.Hash) != release.Hash) throw new InvalidDataException("A verificação SHA-512 do modpack falhou.");
            }
            token.ThrowIfCancellationRequested();
            Commit(temp, path);
            return path;
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}

internal sealed partial class Dashboard
{
    private void ChoosePackRelease(Pack pack)
    {
        var fields = Column();
        using (var dialog = Dialog("Versões no Modrinth", fields))
        {
            dialog.ClientSize = new Size(600, 480);
            fields.Controls.Add(LabelText(pack.Title, 19, Ink, true, 500));
            fields.Controls.Add(LabelText("Por " + pack.Author, 10, Blue, false, 500));
            var games = new StyledComboBox { Width = 520, DropDownStyle = ComboBoxStyle.DropDownList, BackColor = Surface, ForeColor = Ink };
            var versions = new StyledComboBox { Width = 520, DropDownStyle = ComboBoxStyle.DropDownList, BackColor = Surface, ForeColor = Ink };
            Field(fields, "Minecraft", games);
            Field(fields, "Versão do modpack", versions);
            var status = LabelText("Consultando versões publicadas…", 10, Muted, false, 505);
            fields.Controls.Add(status);
            var choose = Btn("Baixar .mrpack", () => dialog.DialogResult = DialogResult.OK, true);
            choose.Enabled = false;
            var close = Btn("Fechar", () => dialog.DialogResult = DialogResult.Cancel);
            fields.Controls.Add(Row(choose, close));
            dialog.CancelButton = close;
            PackRelease[] releases = new PackRelease[0];
            DateTime? cached = null;
            versions.SelectedIndexChanged += (s, e) =>
            {
                var release = versions.SelectedItem as PackRelease;
                choose.Enabled = release != null;
                if (release == null) return;
                status.Text = "Minecraft " + string.Join(", ", release.Games) + "   ·   " +
                    (release.Size / 1048576d).ToString("0.##") + " MiB   ·   SHA-512" +
                    (cached.HasValue ? "   ·   catálogo salvo em " + cached.Value.ToShortDateString() : "");
            };
            games.SelectedIndexChanged += (s, e) =>
            {
                versions.Items.Clear();
                versions.Items.AddRange(releases.Where(v => games.SelectedIndex == 0 || v.Games.Contains((string)games.SelectedItem)).ToArray());
                if (versions.Items.Count > 0) versions.SelectedIndex = 0;
            };
            dialog.Shown += async (s, e) =>
            {
                try
                {
                    releases = await Task.Run(() => ModrinthCatalog.Versions(root, pack.Id, out cached));
                    if (dialog.IsDisposed || !dialog.Visible) return;
                    if (releases.Length == 0) { status.Text = "Este projeto não publicou um .mrpack compatível."; return; }
                    games.Items.Add("Todas as versões");
                    games.Items.AddRange(releases.SelectMany(v => v.Games).Distinct().ToArray());
                    games.SelectedIndex = 0;
                }
                catch (Exception ex) { if (!dialog.IsDisposed && dialog.Visible) status.Text = ErrorText(ex); }
            };
            if (dialog.ShowDialog(this) == DialogResult.OK && versions.SelectedItem is PackRelease)
                DownloadPack(pack, (PackRelease)versions.SelectedItem);
        }
    }

    private async void DownloadPack(Pack pack, PackRelease release)
    {
        if (busy) return;
        var operation = new CancellationTokenSource();
        busy = canCancel = true;
        preparation = operation;
        activity = "Baixando " + pack.Title + " " + release.Number + "…";
        BeginHomeTransfer(pack.Title); if(current!="Início")Go("Downloads"); else if(homeTransfer!=null)viewport.ScrollControlIntoView(homeTransfer);
        IProgress<string> progress = new Progress<string>(value => {
            if (preparation != operation || operation.IsCancellationRequested) return;
            activity = value; UpdateActivityView();
        });
        try
        {
            string path = await Task.Run(() => Vanilla.SavePack(root, pack, release, progress.Report, operation.Token));
            activity = "Download verificado: " + Path.GetFileName(path);
        }
        catch (Exception ex) { activity = operation.IsCancellationRequested ? "Download cancelado." : ErrorText(ex); }
        finally { busy = canCancel = false; preparation = null; operation.Dispose(); if (current == "Downloads") Go(current); EndHomeTransfer(true); }
    }
}
