using System.Collections.ObjectModel;
using System.IO;
using MiniCapture.Resources;

namespace MiniCapture;

public static class CaptureFileIndex
{
    public static string RootDirectory => SettingsPathHelper.DefaultCaptureDirectory;

    public static IReadOnlyList<CaptureImageFile> GetImages(string? folderPath)
    {
        var folder = NormalizeFolder(folderPath);
        if (folder is null)
        {
            return Array.Empty<CaptureImageFile>();
        }

        return EnumerateImageFiles(folder, recursive: false, GetImageExtensions())
            .Select(file => new CaptureImageFile(file))
            .OrderByDescending(file => file.LastWriteTime)
            .ThenBy(file => file.FileName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public static CaptureImageFile? GetLatestImage()
    {
        Directory.CreateDirectory(RootDirectory);

        FileInfo? latest = null;
        foreach (var file in EnumerateImageFiles(RootDirectory, recursive: true, GetImageExtensions()))
        {
            if (latest is null ||
                file.LastWriteTime > latest.LastWriteTime ||
                (file.LastWriteTime == latest.LastWriteTime &&
                    string.Compare(file.Name, latest.Name, StringComparison.OrdinalIgnoreCase) < 0))
            {
                latest = file;
            }
        }

        return latest is null ? null : new CaptureImageFile(latest);
    }

    public static ObservableCollection<FolderTreeNode> BuildFolderTree(
        string? targetFolder = null,
        CaptureImageFile? knownLatest = null)
    {
        var root = RootDirectory;
        Directory.CreateDirectory(root);
        var normalizedTargetFolder = NormalizeFolder(targetFolder) ?? root;

        // The real year/month/day hierarchy exists once, under Pictures, and stays collapsed until a path is selected.
        var miniCapture = BuildDirectoryNode("MiniCapture", root, Strings.Folder_CaptureRoot);

        var pictures = new FolderTreeNode(Strings.Folder_Pictures, null, "\uEB9F");
        pictures.Children.Add(miniCapture);
        pictures.IsExpanded = true;

        // Quick access only jumps; its entries are childless shortcuts so the same folders never appear expanded twice.
        var quickAccess = new FolderTreeNode(Strings.Folder_QuickAccess, null, "\uE734");
        var todayFolder = Path.Combine(root, DateTime.Now.ToString("yyyy"), DateTime.Now.ToString("MM"), DateTime.Now.ToString("dd"));
        if (Directory.Exists(todayFolder))
        {
            quickAccess.Children.Add(new FolderTreeNode(Strings.Folder_Today, todayFolder, "\uE787", DateTime.Now.ToString("yyyy-MM-dd")) { IsShortcut = true });
        }

        var latest = knownLatest;
        if (latest is not null && IsUnderRoot(latest.FolderPath))
        {
            quickAccess.Children.Add(new FolderTreeNode(Strings.Folder_RecentCapture, latest.FolderPath, "\uE81C", latest.ModifiedText) { IsShortcut = true });
        }

        quickAccess.Children.Add(new FolderTreeNode("MiniCapture", root, "\uE8B7", Strings.Folder_CaptureRoot) { IsShortcut = true });
        quickAccess.IsExpanded = true;

        var thisPc = new FolderTreeNode(Strings.Folder_ThisPc, null, "\uEC4E");
        thisPc.Children.Add(pictures);
        if (!IsUnderRoot(normalizedTargetFolder) && BuildExternalPathNode(normalizedTargetFolder) is { } externalPath)
        {
            thisPc.Children.Add(externalPath);
        }

        thisPc.IsExpanded = true;

        return new ObservableCollection<FolderTreeNode>
        {
            quickAccess,
            thisPc
        };
    }

    public static bool IsImagePath(string? path)
    {
        if (!IsOpenCandidatePath(path))
        {
            return false;
        }

        var extension = Path.GetExtension(path);
        return !string.IsNullOrWhiteSpace(extension) && GetImageExtensions().Contains(extension);
    }

    public static bool IsOpenCandidatePath(string? path)
    {
        return !string.IsNullOrWhiteSpace(path) && File.Exists(path);
    }

    public static bool TryCreateImageFile(string? path, out CaptureImageFile? imageFile)
    {
        if (!IsImagePath(path))
        {
            imageFile = null;
            return false;
        }

        return TryCreateOpenCandidate(path, out imageFile);
    }

    public static bool TryCreateOpenCandidate(string? path, out CaptureImageFile? imageFile)
    {
        imageFile = null;
        if (!IsOpenCandidatePath(path))
        {
            return false;
        }

        try
        {
            imageFile = new CaptureImageFile(new FileInfo(path!));
            return true;
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
        catch (NotSupportedException)
        {
            return false;
        }
    }

    public static bool IsUnderRoot(string folderPath)
    {
        try
        {
            var root = EnsureTrailingSeparator(Path.GetFullPath(RootDirectory));
            var folder = EnsureTrailingSeparator(Path.GetFullPath(folderPath));
            return folder.StartsWith(root, StringComparison.OrdinalIgnoreCase);
        }
        catch (ArgumentException)
        {
            return false;
        }
        catch (NotSupportedException)
        {
            return false;
        }
    }

    private static FolderTreeNode? BuildExternalPathNode(string targetFolder)
    {
        var fullPath = Path.GetFullPath(targetFolder);
        var rootPath = Path.GetPathRoot(fullPath);
        if (string.IsNullOrWhiteSpace(rootPath))
        {
            return null;
        }

        var rootName = rootPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (string.IsNullOrWhiteSpace(rootName))
        {
            rootName = rootPath;
        }

        var rootNode = new FolderTreeNode(rootName, rootPath, "\uEDA2", rootPath)
        {
            IsExpanded = true
        };

        var currentNode = rootNode;
        var currentPath = rootPath;
        var relativePath = Path.GetRelativePath(rootPath, fullPath);
        if (!string.Equals(relativePath, ".", StringComparison.Ordinal))
        {
            foreach (var segment in relativePath.Split(
                         [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
                         StringSplitOptions.RemoveEmptyEntries))
            {
                currentPath = Path.Combine(currentPath, segment);
                var child = new FolderTreeNode(segment, currentPath)
                {
                    IsExpanded = true
                };
                currentNode.Children.Add(child);
                currentNode = child;
            }
        }

        AddImmediateDirectories(currentNode, fullPath);
        return rootNode;
    }

    private static void AddImmediateDirectories(FolderTreeNode node, string path)
    {
        foreach (var directory in EnumerateDirectories(path))
        {
            node.Children.Add(new FolderTreeNode(Path.GetFileName(directory), directory));
        }
    }

    private static FolderTreeNode BuildDirectoryNode(string name, string path, string? detail = null)
    {
        var node = new FolderTreeNode(name, path, "\uE8B7", detail);
        foreach (var directory in EnumerateDirectories(path))
        {
            node.Children.Add(BuildDirectoryNode(System.IO.Path.GetFileName(directory), directory));
        }

        return node;
    }

    private static string? NormalizeFolder(string? folderPath)
    {
        var root = RootDirectory;
        Directory.CreateDirectory(root);

        if (string.IsNullOrWhiteSpace(folderPath))
        {
            return root;
        }

        try
        {
            var fullPath = Path.GetFullPath(folderPath);
            return Directory.Exists(fullPath) ? fullPath : root;
        }
        catch (ArgumentException)
        {
            return root;
        }
        catch (NotSupportedException)
        {
            return root;
        }
    }

    internal static HashSet<string> GetImageExtensions()
    {
        var settings = MiniCaptureSettingsStore.Load();
        return FileAssociationRegistrar.GetEnabledExtensions(settings.AdditionalImageExtensions, settings.DisabledImageExtensions)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    internal static IEnumerable<FileInfo> EnumerateImageFiles(
        string folder,
        bool recursive,
        IReadOnlySet<string> imageExtensions)
    {
        foreach (var file in EnumerateFiles(folder, recursive))
        {
            if (imageExtensions.Contains(file.Extension))
            {
                yield return file;
            }
        }
    }

    private static IEnumerable<FileInfo> EnumerateFiles(string folder, bool recursive)
    {
        var pending = new Stack<string>();
        pending.Push(folder);

        while (pending.Count > 0)
        {
            var current = pending.Pop();
            if (recursive)
            {
                foreach (var child in EnumerateDirectories(current).Reverse())
                {
                    pending.Push(child);
                }
            }

            IEnumerable<string> files;
            try
            {
                files = Directory.EnumerateFiles(current);
            }
            catch (IOException)
            {
                continue;
            }
            catch (UnauthorizedAccessException)
            {
                continue;
            }

            foreach (var file in files)
            {
                FileInfo info;
                try
                {
                    info = new FileInfo(file);
                }
                catch (IOException)
                {
                    continue;
                }
                catch (UnauthorizedAccessException)
                {
                    continue;
                }

                yield return info;
            }
        }
    }

    private static IEnumerable<string> EnumerateDirectories(string folder)
    {
        try
        {
            return Directory.EnumerateDirectories(folder)
                .OrderBy(directory => directory, StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }
        catch (IOException)
        {
            return Array.Empty<string>();
        }
        catch (UnauthorizedAccessException)
        {
            return Array.Empty<string>();
        }
    }

    private static string EnsureTrailingSeparator(string path)
    {
        return path.EndsWith(Path.DirectorySeparatorChar)
            ? path
            : path + Path.DirectorySeparatorChar;
    }
}
