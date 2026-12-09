using System.Xml.Linq;

namespace MediaTagFilter.Core;

/// <summary>
/// 程序目录里的标签库。
/// 打开时只读主索引 data/index.xml。
/// 每个标签的目录地址在 data/tags/名称.dirs.xml，文件地址在 data/tags/名称.files.xml。
/// 改颜色或上级分类只改主索引。重命名会改主索引并重命名那两个文件，地址内容不变。
/// </summary>
public sealed class TagStore
{
    private readonly object _gate = new();
    private readonly List<TagDefinition> _tags = [];
    private readonly Dictionary<(string Id, TagTarget Target), HashSet<MediaAddress>> _cache = [];
    private readonly string _indexPath;
    private readonly string _tagsDirectory;

    private TagStore(string dataDirectory)
    {
        DataDirectory = dataDirectory;
        _indexPath = Path.Combine(dataDirectory, "index.xml");
        _tagsDirectory = Path.Combine(dataDirectory, "tags");
    }

    public string DataDirectory { get; }

    /// <summary>
    /// 测试用来模拟主索引写到一半失败。正式界面不要设置它。
    /// </summary>
    internal int FailIndexSaves { get; set; }

    public static TagStore Open(string dataDirectory)
    {
        if (string.IsNullOrWhiteSpace(dataDirectory))
            throw new TagStoreException("没有标签数据文件夹。");

        var full = Path.GetFullPath(dataDirectory);
        Directory.CreateDirectory(full);
        var store = new TagStore(full);
        store.LoadIndex();
        return store;
    }

    public IReadOnlyList<TagDefinition> GetTags()
    {
        lock (_gate)
            return _tags.ToList();
    }

    public TagDefinition? FindById(string id)
    {
        lock (_gate)
        {
            var index = IndexOf(id);
            return index < 0 ? null : _tags[index];
        }
    }

    public TagDefinition CreateTag(string name)
    {
        lock (_gate)
            return CreateTagCore(name);
    }

    public void RenameTag(string id, string newName)
    {
        lock (_gate)
            RenameTagCore(id, newName);
    }

    public void DeleteTag(string id)
    {
        lock (_gate)
            DeleteTagCore(id);
    }

    public void SetColor(string id, string color)
    {
        lock (_gate)
            SetColorCore(id, color);
    }

    public void SetCategory(string id, string? category)
    {
        lock (_gate)
            SetCategoryCore(id, category);
    }

    public void AddAddresses(string id, TagTarget target, IEnumerable<MediaAddress> addresses)
    {
        var copy = addresses.ToList();
        lock (_gate)
            AddAddressesCore(id, target, copy);
    }

    public void RemoveAddresses(string id, TagTarget target, IEnumerable<MediaAddress> addresses)
    {
        var copy = addresses.ToList();
        lock (_gate)
            RemoveAddressesCore(id, target, copy);
    }

    public bool Contains(string id, TagTarget target, MediaAddress address)
    {
        lock (_gate)
            return LoadCached(id, target).Contains(address);
    }

    public IReadOnlyList<MediaAddress> GetAddresses(string id, TagTarget target)
    {
        lock (_gate)
            return LoadCached(id, target).ToList();
    }

    /// <summary>
    /// 多个标签取交集。tagIds 为空且 unionWhenEmpty 为 true 时，返回这一侧全部已记录的地址。
    /// </summary>
    public IReadOnlyList<MediaAddress> Query(TagTarget target, IReadOnlyList<string> tagIds, bool unionWhenEmpty)
    {
        lock (_gate)
            return QueryCore(target, tagIds, unionWhenEmpty);
    }

    private void LoadIndex()
    {
        Directory.CreateDirectory(_tagsDirectory);
        if (!File.Exists(_indexPath))
        {
            _tags.Clear();
            SaveIndex();
            return;
        }

        XDocument document;
        try
        {
            document = XmlIo.Load(_indexPath);
        }
        catch (Exception ex)
        {
            throw new TagStoreException(
                "主索引 data/index.xml 无法读取，程序没有覆盖它。请先备份 data 文件夹，再检查这个文件。",
                ex);
        }

        var root = document.Root;
        if (root == null || root.Name != "tagIndex")
            throw new TagStoreException("主索引 data/index.xml 格式无法识别，程序没有覆盖它。");

        var loaded = new List<TagDefinition>();
        foreach (var node in root.Elements("tag"))
        {
            var id = ((string?)node.Attribute("id") ?? "").Trim();
            var name = ((string?)node.Attribute("name") ?? "").Trim();
            if (id.Length == 0 || name.Length == 0)
                throw new TagStoreException("主索引里有一条没有名称的标签，程序没有覆盖它。");

            var category = ((string?)node.Attribute("category") ?? "").Trim();
            var colorText = (string?)node.Attribute("color");
            var color = ColorCode.TryNormalize(colorText, out var normalized) ? normalized : ColorCode.DefaultFor(loaded.Count);
            var directoryFile = (string?)node.Attribute("directoryFile");
            var fileFile = (string?)node.Attribute("fileFile");
            if (string.IsNullOrWhiteSpace(directoryFile))
                directoryFile = name + ".dirs.xml";
            if (string.IsNullOrWhiteSpace(fileFile))
                fileFile = name + ".files.xml";

            // 确认文件名不会逃出 data/tags。
            _ = SafeTagFilePath(directoryFile);
            _ = SafeTagFilePath(fileFile);
            loaded.Add(new TagDefinition(id, name, category, color, directoryFile, fileFile));
        }

        _tags.Clear();
        _tags.AddRange(loaded);
    }

    private TagDefinition CreateTagCore(string name)
    {
        var validated = TagNameRules.Normalize(name);
        if (_tags.Any(tag => tag.Name.Equals(validated, StringComparison.OrdinalIgnoreCase)))
            throw new TagStoreException("已经有同名标签。");

        var id = Guid.NewGuid().ToString("D");
        var directoryFile = validated + ".dirs.xml";
        var fileFile = validated + ".files.xml";
        var definition = new TagDefinition(id, validated, "", ColorCode.DefaultFor(_tags.Count), directoryFile, fileFile);
        var directoryPath = SafeTagFilePath(directoryFile);
        var filePath = SafeTagFilePath(fileFile);
        EnsureUnusedFile(directoryFile, directoryPath, ignoreTagId: null);
        EnsureUnusedFile(fileFile, filePath, ignoreTagId: null);

        var empty = new HashSet<MediaAddress>();
        WriteAddressFile(directoryPath, empty);
        try
        {
            WriteAddressFile(filePath, empty);
            _tags.Add(definition);
            try
            {
                SaveIndex();
            }
            catch
            {
                _tags.RemoveAll(tag => tag.Id == id);
                throw;
            }
        }
        catch
        {
            TryDelete(directoryPath);
            TryDelete(filePath);
            throw;
        }

        return definition;
    }

    private void RenameTagCore(string id, string newName)
    {
        var index = RequireIndex(id);
        var tag = _tags[index];
        var validated = TagNameRules.Normalize(newName);
        if (_tags.Any(other => other.Id != id && other.Name.Equals(validated, StringComparison.OrdinalIgnoreCase)))
            throw new TagStoreException("已经有同名标签。");
        if (validated == tag.Name)
            return;

        var directoryFile = validated + ".dirs.xml";
        var fileFile = validated + ".files.xml";
        var oldDirectory = SafeTagFilePath(tag.DirectoryFileName);
        var oldFile = SafeTagFilePath(tag.FileFileName);
        var newDirectory = SafeTagFilePath(directoryFile);
        var newFile = SafeTagFilePath(fileFile);
        EnsureUnusedFile(directoryFile, newDirectory, tag.Id);
        EnsureUnusedFile(fileFile, newFile, tag.Id);

        RenameFile(oldDirectory, newDirectory);
        try
        {
            RenameFile(oldFile, newFile);
        }
        catch
        {
            TryRenameBack(newDirectory, oldDirectory);
            throw;
        }

        _tags[index] = tag with { Name = validated, DirectoryFileName = directoryFile, FileFileName = fileFile };
        try
        {
            SaveIndex();
        }
        catch
        {
            _tags[index] = tag;
            TryRenameBack(newDirectory, oldDirectory);
            TryRenameBack(newFile, oldFile);
            throw;
        }
    }

    private void DeleteTagCore(string id)
    {
        var index = RequireIndex(id);
        var tag = _tags[index];
        _tags.RemoveAt(index);
        try
        {
            SaveIndex();
        }
        catch
        {
            _tags.Insert(index, tag);
            throw;
        }

        _cache.Remove((id, TagTarget.Directory));
        _cache.Remove((id, TagTarget.File));
        DeleteTagFile(tag.DirectoryFileName);
        DeleteTagFile(tag.FileFileName);
    }

    private void DeleteTagFile(string fileName)
    {
        try
        {
            var path = SafeTagFilePath(fileName);
            if (File.Exists(path))
                File.Delete(path);
        }
        catch (TagStoreException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new TagStoreException("标签已从索引里去掉，但有个标签文件没能删除。媒体文件没有改动。", ex);
        }
    }

    private void SetColorCore(string id, string color)
    {
        var index = RequireIndex(id);
        var tag = _tags[index];
        var normalized = ColorCode.Normalize(color);
        _tags[index] = tag with { Color = normalized };
        try
        {
            SaveIndex();
        }
        catch
        {
            _tags[index] = tag;
            throw;
        }
    }

    private void SetCategoryCore(string id, string? category)
    {
        var index = RequireIndex(id);
        var tag = _tags[index];
        var normalized = NormalizeCategory(category);
        _tags[index] = tag with { Category = normalized };
        try
        {
            SaveIndex();
        }
        catch
        {
            _tags[index] = tag;
            throw;
        }
    }

    private void AddAddressesCore(string id, TagTarget target, IReadOnlyList<MediaAddress> addresses)
    {
        if (addresses.Count == 0)
            return;

        var set = LoadCached(id, target);
        var changed = false;
        foreach (var address in addresses)
        {
            if (set.Add(address))
                changed = true;
        }

        if (changed)
            WriteAddressFile(PathFor(id, target), set);
    }

    private void RemoveAddressesCore(string id, TagTarget target, IReadOnlyList<MediaAddress> addresses)
    {
        if (addresses.Count == 0)
            return;

        var set = LoadCached(id, target);
        var changed = false;
        foreach (var address in addresses)
        {
            if (set.Remove(address))
                changed = true;
        }

        if (changed)
            WriteAddressFile(PathFor(id, target), set);
    }

    private List<MediaAddress> QueryCore(TagTarget target, IReadOnlyList<string> tagIds, bool unionWhenEmpty)
    {
        if (tagIds.Count == 0)
        {
            if (!unionWhenEmpty)
                return [];

            var union = new HashSet<MediaAddress>();
            foreach (var tag in _tags)
                union.UnionWith(LoadCached(tag.Id, target));
            return union.ToList();
        }

        HashSet<MediaAddress>? intersection = null;
        foreach (var id in tagIds)
        {
            var set = LoadCached(id, target);
            if (intersection == null)
            {
                intersection = new HashSet<MediaAddress>(set);
            }
            else
            {
                intersection.IntersectWith(set);
            }

            if (intersection.Count == 0)
                break;
        }

        return intersection?.ToList() ?? [];
    }

    private HashSet<MediaAddress> LoadCached(string id, TagTarget target)
    {
        var key = (id, target);
        if (_cache.TryGetValue(key, out var cached))
            return cached;

        var path = PathFor(id, target);
        var set = ReadAddressFile(path);
        _cache[key] = set;
        return set;
    }

    private string PathFor(string id, TagTarget target)
    {
        var tag = _tags[RequireIndex(id)];
        var fileName = target == TagTarget.Directory ? tag.DirectoryFileName : tag.FileFileName;
        return SafeTagFilePath(fileName);
    }

    private int RequireIndex(string id)
    {
        var index = IndexOf(id);
        if (index < 0)
            throw new TagStoreException("找不到这个标签。");
        return index;
    }

    private int IndexOf(string id)
    {
        for (var i = 0; i < _tags.Count; i++)
        {
            if (_tags[i].Id == id)
                return i;
        }

        return -1;
    }

    private void SaveIndex()
    {
        var root = new XElement("tagIndex", new XAttribute("version", "1"));
        foreach (var tag in _tags)
        {
            root.Add(new XElement(
                "tag",
                new XAttribute("id", tag.Id),
                new XAttribute("name", tag.Name),
                new XAttribute("category", tag.Category),
                new XAttribute("color", tag.Color),
                new XAttribute("directoryFile", tag.DirectoryFileName),
                new XAttribute("fileFile", tag.FileFileName)));
        }

        var document = new XDocument(new XDeclaration("1.0", "utf-8", null), root);
        try
        {
            if (FailIndexSaves > 0)
            {
                FailIndexSaves--;
                throw new IOException("模拟写入失败");
            }

            AtomicFile.Write(_indexPath, stream => XmlIo.Save(document, stream));
        }
        catch (Exception ex) when (ex is not TagStoreException)
        {
            throw new TagStoreException("写入主索引失败，原来的索引还在。", ex);
        }
    }

    private static void WriteAddressFile(string path, HashSet<MediaAddress> set)
    {
        var root = new XElement("addresses", new XAttribute("version", "1"));
        foreach (var address in set
                     .OrderBy(item => item.VolumeSerial, StringComparer.Ordinal)
                     .ThenBy(item => item.RelativePath, StringComparer.OrdinalIgnoreCase))
        {
            root.Add(new XElement(
                "address",
                new XAttribute("volume", address.VolumeSerial),
                new XAttribute("path", address.RelativePath)));
        }

        var document = new XDocument(new XDeclaration("1.0", "utf-8", null), root);
        try
        {
            AtomicFile.Write(path, stream => XmlIo.Save(document, stream));
        }
        catch (Exception ex) when (ex is not TagStoreException)
        {
            throw new TagStoreException("写入标签文件失败，原来的文件还在。媒体文件没有改动。", ex);
        }
    }

    private static HashSet<MediaAddress> ReadAddressFile(string path)
    {
        var set = new HashSet<MediaAddress>();
        if (!File.Exists(path))
            return set;

        XDocument document;
        try
        {
            document = XmlIo.Load(path);
        }
        catch (Exception ex)
        {
            throw new TagStoreException("无法读取标签文件（没有改动它）：" + Path.GetFileName(path), ex);
        }

        var root = document.Root;
        if (root == null || root.Name != "addresses")
            throw new TagStoreException("标签文件格式无法识别：" + Path.GetFileName(path));

        foreach (var node in root.Elements("address"))
        {
            var volume = (string?)node.Attribute("volume") ?? "";
            var relative = (string?)node.Attribute("path") ?? "";
            set.Add(new MediaAddress(volume, relative));
        }

        return set;
    }

    private void EnsureUnusedFile(string fileName, string path, string? ignoreTagId)
    {
        if (!File.Exists(path))
            return;

        var referenced = _tags.Any(tag =>
            tag.Id != ignoreTagId
            && (tag.DirectoryFileName.Equals(fileName, StringComparison.OrdinalIgnoreCase)
                || tag.FileFileName.Equals(fileName, StringComparison.OrdinalIgnoreCase)));
        if (referenced)
            throw new TagStoreException("同名的标签文件已经存在。");

        if (ignoreTagId != null)
        {
            var self = _tags[RequireIndex(ignoreTagId)];
            if (path.Equals(SafeTagFilePath(self.DirectoryFileName), StringComparison.OrdinalIgnoreCase)
                || path.Equals(SafeTagFilePath(self.FileFileName), StringComparison.OrdinalIgnoreCase))
            {
                return;
            }
        }

        TryDelete(path);
    }

    private string SafeTagFilePath(string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName)
            || fileName is "." or ".."
            || fileName.IndexOfAny(['/', '\\', ':']) >= 0)
        {
            throw new TagStoreException("标签索引里的文件名无效。");
        }

        var path = Path.GetFullPath(Path.Combine(_tagsDirectory, fileName));
        var root = Path.GetFullPath(_tagsDirectory + Path.DirectorySeparatorChar);
        if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            throw new TagStoreException("标签索引里的文件名无效。");
        return path;
    }

    private static string NormalizeCategory(string? category)
    {
        var text = (category ?? "").Trim();
        if (text.Length > 40)
            throw new TagStoreException("上级分类不能超过 40 个字符。");
        if (text.IndexOfAny(['\r', '\n', '\t']) >= 0)
            throw new TagStoreException("上级分类不能包含换行。");
        return text;
    }

    private static void RenameFile(string source, string destination)
    {
        if (string.Equals(source, destination, StringComparison.Ordinal))
            return;
        if (!File.Exists(source))
            throw new TagStoreException("找不到标签文件，索引没有改。");

        try
        {
            if (string.Equals(source, destination, StringComparison.OrdinalIgnoreCase))
            {
                var temp = source + ".renametmp";
                if (File.Exists(temp))
                    temp = source + "." + Guid.NewGuid().ToString("N") + ".renametmp";
                File.Move(source, temp);
                File.Move(temp, destination);
                return;
            }

            if (File.Exists(destination))
                throw new TagStoreException("已经有同名的标签文件。");

            File.Move(source, destination);
        }
        catch (TagStoreException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new TagStoreException("重命名标签文件失败，请确认没有另一个程序正打开 data 文件夹。", ex);
        }
    }

    private static void TryRenameBack(string source, string destination)
    {
        try
        {
            if (File.Exists(source) && !File.Exists(destination))
                File.Move(source, destination);
        }
        catch
        {
            // 回滚失败时，主索引仍指向原来的文件名；调用方会看到错误。
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch
        {
            // 回滚时尽力删除。正式文件的失败会由调用方另外报告。
        }
    }
}
