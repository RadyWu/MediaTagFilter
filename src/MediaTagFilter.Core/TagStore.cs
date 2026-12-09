using System.Xml.Linq;

namespace MediaTagFilter.Core;

/// <summary>
/// 程序目录里的标签库。
/// 打开时只读主索引 data/index.xml。
/// 每个标签的目录地址在 data/tags/名称.dirs.xml，文件地址在 data/tags/名称.files.xml。
/// 改分类颜色、标签分类或显示顺序只改主索引。重命名会改主索引并重命名那两个文件，地址内容不变。
/// 颜色属于分类。同一分类里的标签在画面上使用同一个颜色。标签上留下的 color 不参与显示。
/// </summary>
public sealed class TagStore
{
    private readonly object _gate = new();
    private readonly List<TagDefinition> _tags = [];
    private readonly List<string> _categories = [];
    private readonly Dictionary<string, string> _categoryColors = new(StringComparer.OrdinalIgnoreCase);
    private string _uncategorizedColor = ColorCode.Uncategorized;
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
            return OrderedTags();
    }

    public IReadOnlyList<string> GetCategories()
    {
        lock (_gate)
            return _categories.ToList();
    }

    /// <summary>
    /// 这个分类在画面上的颜色。空字符串是「未分类」。
    /// </summary>
    public string GetCategoryColor(string? category)
    {
        lock (_gate)
            return CategoryColor(category);
    }

    public void SetCategoryColor(string? category, string color)
    {
        lock (_gate)
            SetCategoryColorCore(category, color);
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
        => CreateTag(name, null, null);

    public TagDefinition CreateTag(string name, string? category, string? color = null)
    {
        _ = color;
        lock (_gate)
            return CreateTagCore(name, category);
    }

    public void CreateCategory(string name)
    {
        lock (_gate)
            CreateCategoryCore(name);
    }

    public void RenameCategory(string name, string newName)
    {
        lock (_gate)
            RenameCategoryCore(name, newName);
    }

    public void DeleteCategory(string name)
    {
        lock (_gate)
            DeleteCategoryCore(name);
    }

    public void MoveCategoryBefore(string name, string beforeName)
    {
        lock (_gate)
            MoveCategoryBeforeCore(name, beforeName);
    }

    public void MoveCategoryTo(string name, int index)
    {
        lock (_gate)
            MoveCategoryToCore(name, index);
    }

    public void MoveTag(string id, string? category, int index)
    {
        lock (_gate)
            MoveTagCore(id, category, index);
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

            var category = TagNameRules.NormalizeCategory((string?)node.Attribute("category"));
            var colorText = (string?)node.Attribute("color");
            var color = ColorCode.TryNormalize(colorText, out var normalized) ? normalized : ColorCode.DefaultFor(loaded.Count);
            var directoryFile = (string?)node.Attribute("directoryFile");
            var fileFile = (string?)node.Attribute("fileFile");
            if (string.IsNullOrWhiteSpace(directoryFile))
                directoryFile = name + ".dirs.xml";
            if (string.IsNullOrWhiteSpace(fileFile))
                fileFile = name + ".files.xml";
            var orderText = (string?)node.Attribute("order");
            var order = int.TryParse(orderText, out var parsed) ? parsed : int.MaxValue;

            // 确认文件名不会逃出 data/tags。
            _ = SafeTagFilePath(directoryFile);
            _ = SafeTagFilePath(fileFile);
            loaded.Add(new TagDefinition(id, name, category, color, directoryFile, fileFile, order));
        }

        _categories.Clear();
        _categoryColors.Clear();
        var uncategorizedExplicit = false;
        var categoriesElement = root.Element("categories");
        if (categoriesElement != null)
        {
            if (ColorCode.TryNormalize((string?)categoriesElement.Attribute("uncategorizedColor"), out var looseColor))
            {
                _uncategorizedColor = looseColor;
                uncategorizedExplicit = true;
            }

            foreach (var node in categoriesElement.Elements("category"))
            {
                var categoryName = TagNameRules.NormalizeCategory((string?)node.Attribute("name"));
                if (categoryName.Length == 0 || _categories.Any(item => item.Equals(categoryName, StringComparison.OrdinalIgnoreCase)))
                    continue;
                _categories.Add(categoryName);
                if (ColorCode.TryNormalize((string?)node.Attribute("color"), out var categoryColor))
                    _categoryColors[categoryName] = categoryColor;
            }
        }

        foreach (var tag in loaded)
        {
            if (tag.Category.Length > 0 && _categories.All(item => !item.Equals(tag.Category, StringComparison.OrdinalIgnoreCase)))
                _categories.Add(tag.Category);
        }

        var assignColors = false;
        for (var i = 0; i < _categories.Count; i++)
        {
            var categoryName = _categories[i];
            if (_categoryColors.ContainsKey(categoryName))
                continue;
            var used = loaded
                .Where(tag => tag.Category.Equals(categoryName, StringComparison.OrdinalIgnoreCase))
                .Select(tag => tag.Color);
            _categoryColors[categoryName] = ColorCode.ChooseForGroup(used, i);
            assignColors = true;
        }

        if (!uncategorizedExplicit)
        {
            var loose = loaded.Where(tag => tag.Category.Length == 0).Select(tag => tag.Color).ToList();
            var any = false;
            foreach (var color in loose)
            {
                if (ColorCode.TryNormalize(color, out _))
                {
                    any = true;
                    break;
                }
            }

            _uncategorizedColor = any
                ? ColorCode.ChooseForGroup(loose, _categories.Count)
                : ColorCode.Uncategorized;
            assignColors = true;
        }

        _tags.Clear();
        _tags.AddRange(loaded);
        foreach (var category in _categories.Append(""))
            Renumber(category);
        if (assignColors)
            SaveIndex();
    }

    private TagDefinition CreateTagCore(string name)
        => CreateTagCore(name, null);

    private TagDefinition CreateTagCore(string name, string? category)
    {
        var validated = TagNameRules.Normalize(name);
        if (_tags.Any(tag => tag.Name.Equals(validated, StringComparison.OrdinalIgnoreCase)))
            throw new TagStoreException("已经有同名标签。");

        var id = Guid.NewGuid().ToString("D");
        var directoryFile = validated + ".dirs.xml";
        var fileFile = validated + ".files.xml";
        var normalizedCategory = TagNameRules.NormalizeCategory(category);
        var addedCategory = false;
        if (normalizedCategory.Length > 0)
        {
            addedCategory = EnsureCategoryListed(normalizedCategory);
            normalizedCategory = _categories.First(item => item.Equals(normalizedCategory, StringComparison.OrdinalIgnoreCase));
        }
        var chosenColor = CategoryColor(normalizedCategory);
        var definition = new TagDefinition(
            id,
            validated,
            normalizedCategory,
            chosenColor,
            directoryFile,
            fileFile,
            NextOrder(normalizedCategory));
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
                if (addedCategory)
                {
                    _categories.Remove(normalizedCategory);
                    _categoryColors.Remove(normalizedCategory);
                }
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

    private void SetCategoryColorCore(string? category, string color)
    {
        var normalized = TagNameRules.NormalizeCategory(category);
        var chosen = ColorCode.Normalize(color);
        if (normalized.Length == 0)
        {
            var previous = _uncategorizedColor;
            _uncategorizedColor = chosen;
            try
            {
                SaveIndex();
            }
            catch
            {
                _uncategorizedColor = previous;
                throw;
            }

            return;
        }

        var index = RequireCategory(normalized);
        var key = _categories[index];
        var previousColor = _categoryColors[key];
        _categoryColors[key] = chosen;
        try
        {
            SaveIndex();
        }
        catch
        {
            _categoryColors[key] = previousColor;
            throw;
        }
    }

    private string CategoryColor(string? category)
    {
        var normalized = TagNameRules.NormalizeCategory(category);
        if (normalized.Length == 0)
            return _uncategorizedColor;
        if (_categoryColors.TryGetValue(normalized, out var color))
            return color;
        throw new TagStoreException("找不到这个标签分类。");
    }

    private void SetCategoryCore(string id, string? category)
    {
        var tag = _tags[RequireIndex(id)];
        var normalized = TagNameRules.NormalizeCategory(category);
        if (tag.Category.Equals(normalized, StringComparison.OrdinalIgnoreCase))
            return;
        if (normalized.Length > 0)
            EnsureCategoryListed(normalized);
        MoveTagCore(id, normalized, int.MaxValue);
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
        var categories = new XElement("categories", new XAttribute("uncategorizedColor", _uncategorizedColor));
        foreach (var category in _categories)
        {
            categories.Add(new XElement(
                "category",
                new XAttribute("name", category),
                new XAttribute("color", CategoryColor(category))));
        }
        root.Add(categories);

        foreach (var tag in OrderedTags())
        {
            root.Add(new XElement(
                "tag",
                new XAttribute("id", tag.Id),
                new XAttribute("name", tag.Name),
                new XAttribute("category", tag.Category),
                new XAttribute("color", tag.Color),
                new XAttribute("order", tag.Order),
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

    private List<TagDefinition> OrderedTags()
        => _tags
            .OrderBy(tag => CategoryIndex(tag.Category))
            .ThenBy(tag => tag.Order)
            .ThenBy(tag => tag.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

    private int CategoryIndex(string category)
    {
        if (category.Length == 0)
            return int.MaxValue;
        var index = _categories.FindIndex(item => item.Equals(category, StringComparison.OrdinalIgnoreCase));
        return index < 0 ? int.MaxValue - 1 : index;
    }

    private void CreateCategoryCore(string name)
    {
        var validated = TagNameRules.NormalizeCategoryName(name);
        if (_categories.Any(item => item.Equals(validated, StringComparison.OrdinalIgnoreCase)))
            throw new TagStoreException("已经有同名标签分类。");
        var color = NextCategoryColor();
        _categories.Add(validated);
        _categoryColors[validated] = color;
        try
        {
            SaveIndex();
        }
        catch
        {
            _categories.RemoveAt(_categories.Count - 1);
            _categoryColors.Remove(validated);
            throw;
        }
    }

    private void RenameCategoryCore(string name, string newName)
    {
        var index = RequireCategory(name);
        var validated = TagNameRules.NormalizeCategoryName(newName);
        if (_categories.Where((item, itemIndex) => itemIndex != index)
            .Any(item => item.Equals(validated, StringComparison.OrdinalIgnoreCase)))
            throw new TagStoreException("已经有同名标签分类。");
        if (_categories[index] == validated)
            return;

        var previous = _categories[index];
        var color = _categoryColors[previous];
        _categoryColors.Remove(previous);
        _categories[index] = validated;
        _categoryColors[validated] = color;
        for (var i = 0; i < _tags.Count; i++)
        {
            if (_tags[i].Category == previous)
                _tags[i] = _tags[i] with { Category = validated };
        }

        try
        {
            SaveIndex();
        }
        catch
        {
            _categoryColors.Remove(validated);
            _categories[index] = previous;
            _categoryColors[previous] = color;
            for (var i = 0; i < _tags.Count; i++)
            {
                if (_tags[i].Category == validated)
                    _tags[i] = _tags[i] with { Category = previous };
            }

            throw;
        }
    }

    private void DeleteCategoryCore(string name)
    {
        var index = RequireCategory(name);
        var previous = _categories[index];
        var color = _categoryColors[previous];
        var snapshots = _tags.ToList();
        _categories.RemoveAt(index);
        _categoryColors.Remove(previous);
        var order = NextOrder("");
        for (var i = 0; i < _tags.Count; i++)
        {
            if (_tags[i].Category != previous)
                continue;
            _tags[i] = _tags[i] with { Category = "", Order = order };
            order++;
        }

        try
        {
            SaveIndex();
        }
        catch
        {
            _categories.Insert(index, previous);
            _categoryColors[previous] = color;
            _tags.Clear();
            _tags.AddRange(snapshots);
            throw;
        }
    }

    private void MoveCategoryBeforeCore(string name, string beforeName)
    {
        var from = RequireCategory(name);
        var to = RequireCategory(beforeName);
        if (from == to)
            return;
        if (from < to)
            to--;
        MoveCategoryToCore(name, to);
    }

    private void MoveCategoryToCore(string name, int index)
    {
        var from = RequireCategory(name);
        if (index < 0)
            index = 0;
        if (index > _categories.Count)
            index = _categories.Count;
        if (from == index)
            return;

        var moving = _categories[from];
        _categories.RemoveAt(from);
        if (index > _categories.Count)
            index = _categories.Count;
        _categories.Insert(index, moving);
        try
        {
            SaveIndex();
        }
        catch
        {
            _categories.Remove(moving);
            _categories.Insert(from, moving);
            throw;
        }
    }

    private void MoveTagCore(string id, string? category, int index)
    {
        var tagIndex = RequireIndex(id);
        var tag = _tags[tagIndex];
        var normalized = TagNameRules.NormalizeCategory(category);
        if (normalized.Length > 0)
        {
            var listed = _categories.FirstOrDefault(item => item.Equals(normalized, StringComparison.OrdinalIgnoreCase));
            if (listed == null)
                throw new TagStoreException("没有这个标签分类。");
            normalized = listed;
        }

        var snapshots = _tags.ToList();
        var destination = _tags
            .Where(item => item.Id != id && item.Category == normalized)
            .OrderBy(item => item.Order)
            .ToList();
        if (index < 0)
            index = 0;
        if (index > destination.Count)
            index = destination.Count;
        destination.Insert(index, tag with { Category = normalized });
        for (var i = 0; i < destination.Count; i++)
        {
            var at = IndexOf(destination[i].Id);
            _tags[at] = destination[i] with { Category = normalized, Order = i };
        }

        if (tag.Category != normalized)
            Renumber(tag.Category);

        try
        {
            SaveIndex();
        }
        catch
        {
            _tags.Clear();
            _tags.AddRange(snapshots);
            throw;
        }
    }

    private bool EnsureCategoryListed(string name)
    {
        if (_categories.Any(item => item.Equals(name, StringComparison.OrdinalIgnoreCase)))
            return false;

        var color = NextCategoryColor();
        _categories.Add(name);
        _categoryColors[name] = color;
        return true;
    }

    private string NextCategoryColor()
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var color in _categoryColors.Values)
            used.Add(color);
        used.Add(_uncategorizedColor);
        foreach (var sample in ColorCode.Suggestions)
        {
            if (!used.Contains(sample))
                return sample;
        }

        return ColorCode.DefaultFor(_categories.Count);
    }

    private int NextOrder(string category)
    {
        var orders = _tags.Where(tag => tag.Category == category).Select(tag => tag.Order).ToList();
        return orders.Count == 0 ? 0 : orders.Max() + 1;
    }

    private void Renumber(string category)
    {
        var ordered = _tags
            .Select((tag, index) => (tag, index))
            .Where(item => item.tag.Category == category)
            .OrderBy(item => item.tag.Order)
            .ThenBy(item => item.index)
            .ToList();
        for (var i = 0; i < ordered.Count; i++)
            _tags[ordered[i].index] = ordered[i].tag with { Order = i };
    }

    private int RequireCategory(string name)
    {
        var validated = TagNameRules.NormalizeCategoryName(name);
        var index = _categories.FindIndex(item => item.Equals(validated, StringComparison.OrdinalIgnoreCase));
        if (index < 0)
            throw new TagStoreException("找不到这个标签分类。");
        return index;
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
