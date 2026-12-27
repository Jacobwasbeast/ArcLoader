using System;
using System.IO;
using System.Linq;
using System.Text;
using Arc;

namespace LibrarySelfTest;

internal static class FileCalls
{
    private static readonly string s_folder = ArcLoader.Instance.ConfigDir + "/librarytest";

    public static void Run()
    {
        Results.Add("folder create and delete", () =>
        {
            if (Directory.Exists(s_folder))
                Directory.Delete(s_folder, true);
            Directory.CreateDirectory(s_folder + "/inner");
            return Directory.Exists(s_folder) + "" + Directory.Exists(s_folder + "/none") + File.Exists(s_folder);
        });
        Results.Add("file text", () =>
        {
            string path = s_folder + "/text.txt";
            File.WriteAllText(path, "aé\n");
            File.AppendAllText(path, "b");
            File.WriteAllText(s_folder + "/utf8.txt", "é", Encoding.UTF8);
            return File.ReadAllText(path) + File.ReadAllLines(path).Length + File.ReadLines(path).Count() +
                   File.Exists(path) +
                   File.ReadAllText(s_folder + "/utf8.txt", Encoding.UTF8);
        });
        Results.Add("file lines", () =>
        {
            string path = s_folder + "/lines.txt";
            File.WriteAllLines(path, new[] { "a", "b" });
            File.AppendAllLines(path, new[] { "c" });
            return string.Join(",", File.ReadAllLines(path));
        });
        Results.Add("file bytes", () =>
        {
            string path = s_folder + "/inner/data.bin";
            File.WriteAllBytes(path, new byte[] { 1, 2, 3 });
            return Convert.ToHexString(File.ReadAllBytes(path)) + new FileInfo(path).Length + new FileInfo(path).Exists;
        });
        Results.Add("file copy, move and delete", () =>
        {
            File.Copy(s_folder + "/text.txt", s_folder + "/copy.txt");
            File.Copy(s_folder + "/text.txt", s_folder + "/copy.txt", true);
            File.Move(s_folder + "/copy.txt", s_folder + "/moved.txt");
            File.Move(s_folder + "/moved.txt", s_folder + "/lines.txt", true);
            File.Delete(s_folder + "/utf8.txt");
            File.Delete(s_folder + "/none.txt");
            return File.Exists(s_folder + "/moved.txt") + File.ReadAllText(s_folder + "/lines.txt");
        });
        Results.Add("folder listing",
            () => Names(Directory.GetFiles(s_folder)) + Names(Directory.GetDirectories(s_folder)) +
                  Names(Directory.GetFiles(s_folder, "*.txt")) + Names(Directory.GetFileSystemEntries(s_folder)) +
                  Names(Directory.GetFiles(s_folder, "*", SearchOption.AllDirectories)) +
                  Names(Directory.EnumerateFiles(s_folder).ToArray()) +
                  Names(Directory.EnumerateFiles(s_folder, "*.bin", SearchOption.AllDirectories).ToArray()) +
                  Names(Directory.EnumerateDirectories(s_folder).ToArray()));
        Results.Add("file streams", () =>
        {
            string path = s_folder + "/stream.bin";
            using (FileStream output = File.Create(path))
            {
                output.Write(new byte[] { 1, 2, 3, 4 }, 0, 4);
                output.WriteByte(5);
                output.Flush();
            }

            using (FileStream input = File.OpenRead(path))
            {
                input.Seek(1, SeekOrigin.Begin);
                var bytes = new byte[3];
                int read = input.Read(bytes, 0, bytes.Length);
                return read + Convert.ToHexString(bytes) + input.ReadByte() + input.ReadByte() + input.Length +
                       input.Position;
            }
        });
        Results.Add("file readers and writers", () =>
        {
            string path = s_folder + "/writer.txt";
            using (var writer = new StreamWriter(path))
            {
                writer.WriteLine("one");
                writer.Write("two");
            }

            using (var writer = new StreamWriter(path, true))
                writer.Write('3');
            using var reader = new StreamReader(path);
            return reader.ReadLine() + reader.EndOfStream + reader.ReadToEnd();
        });
        Results.Add("file encodings", () =>
        {
            string path = s_folder + "/encoded.txt";
            string text = "";
            foreach (Encoding encoding in new[] { Encoding.UTF8, Encoding.Unicode, Encoding.Latin1 })
            {
                File.WriteAllText(path, "é\r\nb\rc", encoding);
                text += Convert.ToHexString(File.ReadAllBytes(path)) + File.ReadAllText(path, encoding).Length +
                        string.Join(",", File.ReadLines(path, encoding)) +
                        string.Join("|", File.ReadAllLines(path, encoding));
            }

            File.WriteAllLines(path, new[] { "a", "b" }.Where(line => line != "a"), Encoding.UTF8);
            File.AppendAllText(path, "c", Encoding.UTF8);
            return text + File.ReadAllText(path) + new FileInfo(path).Length;
        });
        Results.Add("file calls without waiting", () =>
        {
            string path = s_folder + "/async.txt";
            File.WriteAllTextAsync(path, "a\n").GetAwaiter().GetResult();
            File.AppendAllTextAsync(path, "b").GetAwaiter().GetResult();
            string text = File.ReadAllTextAsync(path).GetAwaiter().GetResult() +
                          File.ReadAllLinesAsync(path).GetAwaiter().GetResult().Length;
            File.WriteAllLinesAsync(path, new[] { "c", "d" }).GetAwaiter().GetResult();
            text += File.ReadAllText(path);
            File.WriteAllBytesAsync(path, new byte[] { 1, 2 }).GetAwaiter().GetResult();
            return text + File.ReadAllBytesAsync(path).GetAwaiter().GetResult().Length;
        });
        Results.Add("file open modes", () =>
        {
            string path = s_folder + "/open.txt";
            using (StreamWriter writer = File.CreateText(path))
                writer.Write("one");
            using (StreamWriter writer = File.AppendText(path))
                writer.Write("two");
            using (FileStream file = File.Open(path, FileMode.Open))
                file.WriteByte(65);
            using (FileStream file = File.Open(path, FileMode.Append, FileAccess.Write))
                file.WriteByte(66);
            using (FileStream file = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                file.ReadByte();
            using (FileStream file = File.OpenWrite(path))
                file.SetLength(5);
            File.AppendAllBytes(path, new byte[] { 67 });
            using StreamReader reader = File.OpenText(path);
            return reader.ReadToEnd();
        });
        Results.Add("folder details", () =>
        {
            var folder = new DirectoryInfo(s_folder);
            DirectoryInfo made = folder.CreateSubdirectory("made/deep");
            string text = made.Name + made.Exists + made.Parent.Name +
                          Directory.CreateDirectory(s_folder + "/made").Name +
                          Directory.GetParent(s_folder + "/made").Name;
            return text;
        });
        Results.Add("folder contents", () =>
        {
            var folder = new DirectoryInfo(s_folder);
            return Names(folder.GetFiles().Select(file => file.FullName).ToArray()) +
                   Names(folder.GetFiles("*.txt").Select(file => file.FullName).ToArray()) +
                   Names(folder.GetFiles("*.bin", SearchOption.AllDirectories).Select(file => file.FullName)
                       .ToArray()) +
                   Names(folder.GetDirectories().Select(item => item.FullName).ToArray()) +
                   Names(folder.GetDirectories("d*", SearchOption.AllDirectories).Select(item => item.FullName)
                       .ToArray()) +
                   Names(folder.EnumerateFiles().Select(file => file.Name).ToArray()) +
                   Names(folder.EnumerateFiles("*.txt").Select(file => file.Name).ToArray()) +
                   Names(folder.EnumerateDirectories().Select(item => item.Name).ToArray()) +
                   Names(folder.EnumerateFileSystemInfos().Select(item => item.Name).ToArray()) +
                   Names(folder.GetFileSystemInfos().Select(item => item.Name).ToArray());
        });
        Results.Add("folder search", () =>
        {
            var made = new DirectoryInfo(s_folder + "/made/deep");
            string text = Names(Directory.GetDirectories(s_folder, "m*")) +
                          Names(Directory.GetDirectories(s_folder, "*", SearchOption.AllDirectories)) +
                          Names(Directory.EnumerateDirectories(s_folder, "m*").ToArray()) +
                          Names(Directory.EnumerateFiles(s_folder, "*.txt").ToArray()) +
                          Names(Directory.EnumerateFileSystemEntries(s_folder).ToArray()) +
                          Names(Directory.GetFileSystemEntries(s_folder, "*.*"));
            made.Delete();
            Directory.Move(s_folder + "/made", s_folder + "/renamed");
            Directory.Delete(s_folder + "/renamed");
            new DirectoryInfo(s_folder + "/created").Create();
            new DirectoryInfo(s_folder + "/created").Delete(true);
            return text + made.Exists;
        });
        Results.Add("file details", () =>
        {
            File.WriteAllText(s_folder + "/details.txt", "abc");
            var file = new FileInfo(s_folder + "/details.txt");
            string text = file.Name + file.Extension + file.Directory.Name + Path.GetFileName(file.DirectoryName) +
                          file.CopyTo(s_folder + "/details2.txt").Length +
                          file.CopyTo(s_folder + "/details2.txt", true).Name;
            using (StreamReader reader = file.OpenText())
                text += reader.ReadToEnd();
            using (FileStream stream = file.OpenRead())
                text += stream.Length + Path.GetFileName(stream.Name);
            file.Delete();
            file.Refresh();
            return text + file.Exists;
        });
        Results.Add("missing file", () => File.ReadAllText(s_folder + "/none.txt"));
        Results.Add("folder cleanup", () =>
        {
            Directory.Delete(s_folder, true);
            return Directory.Exists(s_folder);
        });
    }

    private static string Names(string[] paths)
    {
        return "[" + string.Join(",", paths.Select(Path.GetFileName).Order(StringComparer.Ordinal)) + "]";
    }
}
