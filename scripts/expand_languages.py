#!/usr/bin/env python3
"""
Expands shared/languages/ to 108 programming/markup/data languages with rich
predefined functions, methods, properties, and HTML5/CSS3 definitions.
"""

import json
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
LANGS_DIR = ROOT / "shared" / "languages"
ANDROID_LANGS_DIR = ROOT / "mobile" / "NotePadPSD.Android" / "app" / "src" / "main" / "assets" / "languages"

HTML5_FUNCTIONS = [
    "<!DOCTYPE html>", "<html>", "<head>", "<title>", "<meta charset=\"UTF-8\">",
    "<meta name=\"viewport\" content=\"width=device-width, initial-scale=1.0\">",
    "<link rel=\"stylesheet\" href=\"\">", "<script src=\"\"></script>", "<style>",
    "<body>", "<header>", "<nav>", "<main>", "<section>", "<article>", "<aside>", "<footer>",
    "<h1>", "<h2>", "<h3>", "<h4>", "<h5>", "<h6>", "<p>", "<div>", "<span>",
    "<a href=\"\">", "<img src=\"\" alt=\"\">", "<button type=\"button\">",
    "<form action=\"\" method=\"post\">", "<input type=\"text\" placeholder=\"\">",
    "<label for=\"\">", "<select>", "<option value=\"\">", "<textarea>",
    "<ul>", "<ol>", "<li>", "<table>", "<thead>", "<tbody>", "<tr>", "<th>", "<td>",
    "<canvas>", "<video controls>", "<audio controls>", "<source src=\"\" type=\"\">",
    "<picture>", "<figure>", "<figcaption>", "<details>", "<summary>", "<dialog>",
    "<template>", "<slot>", "<progress>", "<meter>", "<time>", "<mark>", "<code >", "<pre>",
    "class=\"\"", "id=\"\"", "style=\"\"", "data-", "aria-label=\"\"", "role=\"\""
]

CSS3_FUNCTIONS = [
    "display: flex;", "display: grid;", "display: inline-flex;", "display: block;", "display: none;",
    "flex-direction: row;", "flex-direction: column;", "flex-wrap: wrap;",
    "justify-content: center;", "justify-content: space-between;", "align-items: center;",
    "grid-template-columns: repeat(auto-fit, minmax(240px, 1fr));", "grid-template-rows:",
    "gap: 1rem;", "row-gap:", "column-gap:", "position: relative;", "position: absolute;",
    "position: fixed;", "position: sticky;", "top: 0;", "right: 0;", "bottom: 0;", "left: 0;",
    "width: 100%;", "max-width:", "min-width:", "height: 100vh;", "aspect-ratio: 16 / 9;",
    "margin: 0 auto;", "padding: 1rem;", "box-sizing: border-box;",
    "color:", "background-color:", "background: linear-gradient(135deg, #007acc, #6366f1);",
    "border: 1px solid;", "border-radius: 8px;", "box-shadow: 0 4px 16px rgba(0,0,0,0.15);",
    "backdrop-filter: blur(10px);", "opacity: 1;", "overflow: hidden;", "z-index: 10;",
    "font-family: system-ui, sans-serif;", "font-size: clamp(1rem, 2vw, 1.5rem);",
    "font-weight: 600;", "line-height: 1.5;", "text-align: center;", "text-decoration: none;",
    "transform: translateY(-2px);", "transition: all 0.2s ease-in-out;",
    "animation:", "@media (max-width: 768px)", "@keyframes", "@import", ":root { --primary: #007acc; }",
    "var(--)", "calc(100% - 2rem)", "clamp(1rem, 2.5vw, 2rem)", "min()", "max()",
    "rgb()", "rgba()", "hsl()", "hsla()", "linear-gradient()", "radial-gradient()", "url()"
]

PREDEFINED_FUNCTIONS = {
    "html": HTML5_FUNCTIONS,
    "css": CSS3_FUNCTIONS,
    "scss": CSS3_FUNCTIONS + ["@mixin", "@include", "@extend", "@use", "@forward", "color.mix()", "math.div()"],
    "less": CSS3_FUNCTIONS + ["lighten()", "darken()", "fade()", "mix()"],
    "csharp": [
        "Console.WriteLine()", "Console.ReadLine()", "string.IsNullOrWhiteSpace()", "string.IsNullOrEmpty()",
        "string.Join()", "string.Format()", "Task.Run()", "Task.WhenAll()", "Task.Delay()",
        "File.ReadAllTextAsync()", "File.WriteAllTextAsync()", "Path.Combine()", "Directory.GetFiles()",
        "JsonSerializer.Serialize()", "JsonSerializer.Deserialize()", "Regex.Match()", "Regex.Replace()",
        "Enumerable.Range()", "Select()", "Where()", "OrderBy()", "FirstOrDefault()", "ToList()",
        "StringBuilder.AppendLine()", "Guid.NewGuid()", "DateTime.UtcNow", "Math.Clamp()"
    ],
    "python": [
        "print()", "len()", "range()", "enumerate()", "zip()", "sorted()", "reversed()", "map()", "filter()",
        "isinstance()", "issubclass()", "type()", "open()", "input()", "int()", "str()", "float()", "bool()",
        "list()", "dict()", "set()", "tuple()", "any()", "all()", "sum()", "min()", "max()", "abs()", "round()",
        "json.loads()", "json.dumps()", "os.path.join()", "pathlib.Path()", "asyncio.run()", "re.compile()",
        "re.search()", "re.sub()", "datetime.datetime.now()", "collections.defaultdict()"
    ],
    "javascript": [
        "console.log()", "console.error()", "console.warn()", "console.table()",
        "document.querySelector()", "document.querySelectorAll()", "document.getElementById()",
        "document.createElement()", "addEventListener()", "removeEventListener()",
        "fetch()", "Response.json()", "JSON.parse()", "JSON.stringify()",
        "Object.keys()", "Object.values()", "Object.entries()", "Object.assign()",
        "Array.isArray()", "Array.from()", "map()", "filter()", "reduce()", "forEach()", "find()", "some()", "every()",
        "Promise.all()", "Promise.race()", "setTimeout()", "setInterval()", "clearTimeout()",
        "Math.max()", "Math.min()", "Math.floor()", "Math.round()", "Math.random()", "localStorage.getItem()"
    ],
    "typescript": [
        "console.log()", "console.error()", "document.querySelector()", "fetch()", "JSON.parse()", "JSON.stringify()",
        "Object.keys()", "Object.entries()", "Promise.all()", "Array.from()", "Partial<T>", "Required<T>",
        "Readonly<T>", "Record<K, V>", "Pick<T, K>", "Omit<T, K>", "ReturnType<T>", "Parameters<T>"
    ],
    "java": [
        "System.out.println()", "System.err.println()", "String.format()", "String.valueOf()", "String.join()",
        "Objects.requireNonNull()", "Collections.sort()", "Arrays.asList()", "List.of()", "Map.of()", "Set.of()",
        "Optional.ofNullable()", "Files.readString()", "Files.writeString()", "Paths.get()",
        "Stream.of()", "collect(Collectors.toList())", "CompletableFuture.supplyAsync()", "Math.max()"
    ],
    "cpp": [
        "std::cout", "std::cerr", "std::cin", "std::endl", "std::string", "std::string_view",
        "std::vector", "std::map", "std::unordered_map", "std::set", "std::optional", "std::variant",
        "std::unique_ptr", "std::shared_ptr", "std::make_unique()", "std::make_shared()",
        "std::sort()", "std::find()", "std::transform()", "std::move()", "std::getline()", "printf()"
    ],
    "c": [
        "printf()", "fprintf()", "sprintf()", "snprintf()", "scanf()", "fgets()", "puts()",
        "malloc()", "calloc()", "realloc()", "free()", "memcpy()", "memmove()", "memset()", "memcmp()",
        "strlen()", "strcmp()", "strncmp()", "strcpy()", "strncpy()", "strcat()", "strchr()", "strstr()",
        "fopen()", "fclose()", "fread()", "fwrite()", "fseek()", "ftell()", "exit()", "sizeof()"
    ],
    "go": [
        "fmt.Println()", "fmt.Printf()", "fmt.Sprintf()", "fmt.Errorf()", "errors.New()", "errors.Is()",
        "make()", "len()", "cap()", "append()", "copy()", "delete()", "close()", "panic()", "recover()",
        "json.Marshal()", "json.Unmarshal()", "http.HandleFunc()", "http.ListenAndServe()",
        "context.Background()", "context.WithTimeout()", "sync.WaitGroup", "strings.Split()", "strings.Join()"
    ],
    "rust": [
        "println!()", "eprintln!()", "format!()", "vec![]", "panic!()", "assert_eq!()", "dbg!()",
        "String::from()", "String::new()", "Vec::new()", "HashMap::new()", "BTreeMap::new()",
        "Option::Some()", "Option::None", "Result::Ok()", "Result::Err()", "unwrap_or_default()",
        "iter()", "into_iter()", "map()", "filter()", "collect()", "std::fs::read_to_string()"
    ],
    "sql": [
        "SELECT", "FROM", "WHERE", "INNER JOIN", "LEFT JOIN", "RIGHT JOIN", "FULL OUTER JOIN", "GROUP BY",
        "HAVING", "ORDER BY", "LIMIT", "OFFSET", "COUNT(*)", "SUM()", "AVG()", "MIN()", "MAX()",
        "COALESCE()", "NULLIF()", "CAST()", "CONVERT()", "ROW_NUMBER() OVER()", "RANK() OVER()",
        "LOWER()", "UPPER()", "TRIM()", "SUBSTRING()", "CURRENT_TIMESTAMP", "CASE WHEN THEN ELSE END"
    ],
    "php": [
        "echo", "print_r()", "var_dump()", "strlen()", "str_replace()", "str_contains()", "substr()",
        "explode()", "implode()", "trim()", "array_map()", "array_filter()", "array_merge()", "array_keys()",
        "json_encode()", "json_decode()", "isset()", "empty()", "count()", "in_array()", "preg_match()", "header()"
    ],
    "kotlin": [
        "println()", "print()", "listOf()", "mutableListOf()", "mapOf()", "mutableMapOf()", "setOf()",
        "emptyList()", "requireNotNull()", "checkNotNull()", "let {}", "apply {}", "also {}", "run {}", "with() {}",
        "forEach {}", "map {}", "filter {}", "firstOrNull()", "launch {}", "async {}", "withContext() {}"
    ],
    "swift": [
        "print()", "debugPrint()", "fatalError()", "precondition()", "assert()",
        "DispatchQueue.main.async {}", "JSONDecoder().decode()", "JSONEncoder().encode()",
        "URLSession.shared.dataTask()", "map {}", "compactMap {}", "filter {}", "reduce()"
    ],
    "dart": [
        "print()", "Future.delayed()", "Future.wait()", "StreamBuilder()", "StatefulWidget", "StatelessWidget",
        "setState(() {})", "Scaffold()", "AppBar()", "Container()", "Column()", "Row()", "Text()"
    ],
    "bash": [
        "echo", "printf", "read -r", "grep -rn", "awk", "sed -i", "find . -name", "xargs", "curl -sL",
        "jq '.'", "mkdir -p", "chmod +x", "export", "source", "trap", "set -euo pipefail"
    ],
    "powershell": [
        "Write-Host", "Write-Output", "Write-Warning", "Write-Error", "Get-Content", "Set-Content",
        "Get-ChildItem", "Select-String", "Where-Object", "ForEach-Object", "Sort-Object", "Measure-Object",
        "Invoke-RestMethod", "ConvertTo-Json", "ConvertFrom-Json", "Test-Path", "New-Item", "Join-Path"
    ],
    "ruby": [
        "puts", "print", "p", "gets", "each do |x|", "map {}", "select {}", "reject {}", "reduce()",
        "attr_accessor", "attr_reader", "require", "require_relative", "File.read()", "JSON.parse()"
    ],
}

EXTRA_LANGUAGES = [
    ("vue", "Vue.js SFC", "hypertext", [".vue"], "//", "<!--", "-->", ["template", "script", "style", "setup", "ref", "reactive", "computed", "watch", "onMounted", "defineProps", "defineEmits"], ["Ref", "ComputedRef"], HTML5_FUNCTIONS[:20] + ["defineProps()", "defineEmits()", "ref()", "reactive()", "computed()", "watch()", "onMounted()"]),
    ("svelte", "Svelte", "hypertext", [".svelte"], "//", "<!--", "-->", ["script", "style", "each", "if", "else", "await", "then", "catch", "export", "let"], [], HTML5_FUNCTIONS[:20] + ["onMount()", "createEventDispatcher()", "$derived()", "$state()", "$effect()"]),
    ("astro", "Astro", "hypertext", [".astro"], "//", "<!--", "-->", ["Astro", "props", "slot", "client:load", "client:visible"], [], HTML5_FUNCTIONS[:20] + ["Astro.props", "Astro.glob()", "Astro.redirect()"]),
    ("sass", "Sass (Indented)", "css", [".sass"], "//", "/*", "*/", ["@mixin", "@include", "@extend", "@use", "@forward"], [], CSS3_FUNCTIONS),
    ("stylus", "Stylus", "css", [".styl"], "//", "/*", "*/", ["for", "in", "if", "else", "return"], [], CSS3_FUNCTIONS),
    ("tsql", "T-SQL (SQL Server)", "sql", [".tsql"], "--", "/*", "*/", ["SELECT", "FROM", "WHERE", "DECLARE", "BEGIN", "END", "EXEC", "PROC", "NOLOCK"], ["INT", "NVARCHAR", "BIT", "DATETIME2", "UNIQUEIDENTIFIER"], PREDEFINED_FUNCTIONS["sql"] + ["GETDATE()", "NEWID()", "ISNULL()", "SCOPE_IDENTITY()", "STRING_AGG()"]),
    ("plsql", "PL/SQL (Oracle)", "sql", [".pls", ".plb", ".pck"], "--", "/*", "*/", ["DECLARE", "BEGIN", "END", "EXCEPTION", "WHEN", "PROCEDURE", "FUNCTION", "PACKAGE", "CURSOR"], ["VARCHAR2", "NUMBER", "DATE", "CLOB", "BOOLEAN"], PREDEFINED_FUNCTIONS["sql"] + ["NVL()", "SYSDATE", "DBMS_OUTPUT.PUT_LINE()", "TO_CHAR()", "TO_DATE()"]),
    ("sqlite", "SQLite SQL", "sql", [".sqlite.sql"], "--", "/*", "*/", ["SELECT", "PRAGMA", "VACUUM", "AUTOINCREMENT", "WITHOUT ROWID"], ["INTEGER", "TEXT", "REAL", "BLOB"], PREDEFINED_FUNCTIONS["sql"] + ["IFNULL()", "TYPEOF()", "JSON_EXTRACT()", "LAST_INSERT_ROWID()"]),
    ("prisma", "Prisma Schema", "cpp", [".prisma"], "//", "/*", "*/", ["model", "enum", "datasource", "generator", "relation", "id", "unique", "default", "map"], ["String", "Int", "Float", "Boolean", "DateTime", "Json"], ["@id", "@default(autoincrement())", "@default(uuid())", "@default(now())", "@updatedAt", "@relation()"]),
    ("zsh", "Zsh Shell", "bash", [".zsh", ".zshrc"], "#", "", "", ["if", "then", "else", "fi", "for", "do", "done", "autoload", "setopt", "zstyle"], [], PREDEFINED_FUNCTIONS["bash"]),
    ("fish", "Fish Shell", "bash", [".fish"], "#", "", "", ["function", "end", "set", "if", "else", "for", "in", "switch", "case"], [], ["echo", "set -gx", "string match", "math", "status", "abbr"]),
    ("k8s", "Kubernetes YAML", "yaml", [".k8s.yaml", ".k8s.yml"], "#", "", "", ["apiVersion", "kind", "metadata", "spec", "containers", "replicas", "selector", "template"], ["Deployment", "Service", "Ingress", "ConfigMap", "Secret", "Pod"], ["apiVersion: apps/v1", "kind: Deployment", "kind: Service", "kubectl apply -f"]),
    ("bicep", "Azure Bicep", "cpp", [".bicep"], "//", "/*", "*/", ["param", "var", "resource", "module", "output", "targetScope", "existing"], ["string", "int", "bool", "object", "array"], ["resourceGroup()", "subscription()", "uniqueString()", "concat()", "format()"]),
    ("ansible", "Ansible YAML", "yaml", [".ansible.yml", "playbook.yml"], "#", "", "", ["hosts", "tasks", "vars", "handlers", "roles", "become", "when", "loop", "register"], [], ["ansible.builtin.copy", "ansible.builtin.shell", "ansible.builtin.apt", "ansible.builtin.service", "debug:"]),
    ("glsl", "GLSL Shader", "cpp", [".glsl", ".vert", ".frag", ".comp"], "//", "/*", "*/", ["uniform", "in", "out", "layout", "location", "void", "main", "return", "if", "else", "for"], ["vec2", "vec3", "vec4", "mat3", "mat4", "float", "int", "sampler2D"], ["texture()", "normalize()", "dot()", "cross()", "mix()", "clamp()", "smoothstep()", "length()"]),
    ("hlsl", "HLSL Shader", "cpp", [".hlsl", ".fx"], "//", "/*", "*/", ["cbuffer", "struct", "return", "if", "else", "for"], ["float2", "float3", "float4", "float4x4", "Texture2D", "SamplerState"], ["Sample()", "normalize()", "dot()", "cross()", "lerp()", "saturate()", "mul()"]),
    ("wgsl", "WGSL (WebGPU)", "rust", [".wgsl"], "//", "/*", "*/", ["fn", "var", "let", "const", "struct", "@vertex", "@fragment", "@compute", "@group", "@binding"], ["f32", "i32", "u32", "vec2", "vec3", "vec4", "mat4x4"], ["normalize()", "dot()", "cross()", "mix()", "clamp()", "textureSample()"]),
    ("cuda", "CUDA C++", "cpp", [".cu", ".cuh"], "//", "/*", "*/", ["__global__", "__device__", "__host__", "__shared__", "threadIdx", "blockIdx", "blockDim"], ["dim3", "cudaError_t", "float", "int"], ["cudaMalloc()", "cudaMemcpy()", "cudaFree()", "__syncthreads()", "cudaDeviceSynchronize()"]),
    ("apex", "Salesforce Apex", "cpp", [".cls", ".trigger"], "//", "/*", "*/", ["public", "private", "global", "class", "trigger", "on", "before", "after", "insert", "update"], ["Id", "String", "Integer", "Boolean", "List", "Map", "Set", "SObject"], ["System.debug()", "Database.insert()", "Database.query()", "Test.startTest()", "Test.stopTest()"]),
    ("asciidoc", "AsciiDoc", "markdown", [".adoc", ".asciidoc"], "//", "////", "////", ["= ", "== ", "=== ", "[source]", "ifdef::", "endif::"], [], ["include::[]", "image::[]", "link:[]"]),
    ("rst", "reStructuredText", "markdown", [".rst"], "..", "", "", [".. code-block::", ".. note::", ".. warning::", ".. toctree::"], [], [".. code-block:: python", ".. image::"]),
]


def main() -> None:
    LANGS_DIR.mkdir(parents=True, exist_ok=True)
    ANDROID_LANGS_DIR.mkdir(parents=True, exist_ok=True)

    # 1. Enrich all existing language JSONs with `functions`
    for path in sorted(LANGS_DIR.glob("*.json")):
        data = json.loads(path.read_text(encoding="utf-8"))
        lang_id = data.get("id", path.stem)
        funcs = list(PREDEFINED_FUNCTIONS.get(lang_id, []))
        # Fallback: include useful snippets/typeKeywords/keywords if language has no explicit table
        if not funcs:
            funcs = [f"{kw}()" if kw in ("print", "echo", "printf", "len") else kw for kw in data.get("keywords", [])[:15]]
        data["functions"] = funcs
        if lang_id == "html":
            data["name"] = "HTML5"
            data["keywords"] = sorted(set(data.get("keywords", []) + ["article", "aside", "audio", "canvas", "details", "dialog", "figcaption", "figure", "footer", "header", "main", "mark", "nav", "picture", "progress", "section", "summary", "template", "time", "video"]))
        elif lang_id == "css":
            data["name"] = "CSS3"
            data["keywords"] = sorted(set(data.get("keywords", []) + ["backdrop-filter", "aspect-ratio", "grid-template-columns", "justify-content", "align-items", "flex-direction", "transform", "transition", "animation", "clamp", "calc", "var"]))
        path.write_text(json.dumps(data, indent=2), encoding="utf-8")

    # 2. Add 21 extra languages -> 108 total languages
    for lang_id, name, lexer, exts, lc, bcs, bce, kws, types, funcs in EXTRA_LANGUAGES:
        obj = {
            "id": lang_id,
            "name": name,
            "scintillaLexer": lexer,
            "extensions": exts,
            "lineComment": lc,
            "blockCommentStart": bcs,
            "blockCommentEnd": bce,
            "foldStart": "{",
            "foldEnd": "}",
            "functionRegex": "",
            "keywords": kws,
            "typeKeywords": types,
            "functions": funcs,
            "snippets": [f"{k} " for k in kws[:5]],
        }
        (LANGS_DIR / f"{lang_id}.json").write_text(json.dumps(obj, indent=2), encoding="utf-8")

    # 3. Sync to Android assets
    for path in LANGS_DIR.glob("*.json"):
        (ANDROID_LANGS_DIR / path.name).write_text(path.read_text(encoding="utf-8"), encoding="utf-8")

    total = len(list(LANGS_DIR.glob("*.json")))
    print(f"Total language definitions: {total}")


if __name__ == "__main__":
    main()
