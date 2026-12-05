# Unity Meta Audit

**Find missing scripts and broken asset references before shipping your Unity game.**  
Unity 项目资源健康检查工具：在编辑器中定位丢失脚本及疑似断开的对象引用，另提供独立的 Python 元数据审计。

[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)
[![Editor package: preview](https://img.shields.io/badge/editor%20package-0.5.1%20preview-orange.svg)](unity-package/package.json)

## New: offline project handoff verification — v0.6.0 CLI

Transferring a Unity project via ZIP or USB? Verify that the received Assets, Packages and ProjectSettings files match a sender-generated SHA-256 manifest before extracting or opening Unity.

```sh
python unity_handoff.py snapshot "D:/GameProject" > handoff.json
python unity_handoff.py verify "E:/GameProject.zip" handoff.json
```

Reports missing, added and modified files, including same-size changes. No Unity installation or network is required. This checks transfer integrity, not project health or buildability. The native editor package remains at v0.5.1 preview.

[Full handoff instructions and limitations / 工程交付验收教程](docs/handoff.md)

## Try it and share feedback / 试用与反馈

- [Install the editor package](#install--安装) · [Download source ZIP](https://github.com/0530ry/unity-meta-audit/archive/refs/heads/main.zip)
- [Report a bug or suggest a feature](https://github.com/0530ry/unity-meta-audit/issues/new/choose)
- [Version archive / 历史版本](docs/versions.md) · [Manual validation checklist](docs/unity-smoke-test.md)

Seeking early testers on Unity 2022.3 LTS or later. Please test on a disposable project first and report the actual result. No need to star the repository to use the tool.

## Unity Editor package — v0.5.1 preview

Target: Unity 2022.3 LTS and later (compatibility not yet verified in a running editor). No Python required for the editor features. No account, telemetry or external service needed by the scanner.

### Install / 安装

1. Ensure Git is installed and accessible to Unity.
2. Open Window > Package Manager and select Add package from git URL (the label can vary with editor version).
3. Paste the following URL:

```text
https://github.com/0530ry/unity-meta-audit.git?path=/unity-package
```

4. Open **Tools > Unity Meta Audit**, choose the scan scope, then click Scan project.

Alternative: download the repository ZIP, extract it and use Add package from disk to select unity-package/package.json. For reproducible projects, pin the Git dependency to a reviewed commit rather than tracking main.

### v0.5.1 stability update / 稳定性修复

Both editor report exporters now require a new destination file and refuse overwrites. Saved-scene and storage scans share path validation that rejects paths outside Assets and detected symbolic links. Storage hashing checks cancellation between 256 KiB blocks. This is not a sandbox against concurrent filesystem changes.

Shared C# file handling can be tested outside Unity using .NET 8:

```sh
dotnet run --project tests-dotnet/AuditFiles.Tests/AuditFiles.Tests.csproj --configuration Release
```

The workflow runs these checks on Windows and Linux. They do not compile or exercise Unity-dependent code; see the manual validation checklist for editor testing.

### Asset Storage / 资源存储分析

Open **Tools > Unity Meta Audit - Storage** and click **Scan Assets**. The separate window indexes imported source files under Assets, lists the top 100 largest files and groups nonempty same-size files with matching SHA-256 hashes. Select Locate to find an asset in the Project window, or export a new local JSON report. Cancellation and unreadable or linked source paths produce partial results.

重复文件检测只比较源文件字节；即使字节完全相同，GUID、导入设置、资源引用和用途也可能不同。不要直接删除检测到的重复文件。报告的额外源文件大小是理论重复字节数，不代表可安全释放的空间、最终游戏包大小或运行时内存。只统计 AssetDatabase 已识别的 Assets 源文件，不包含 Library、Packages、.meta 或未导入的文件。大型资源的哈希计算可能暂时占用编辑器主线程；在文件不变动时扫描。

### Saved scene scan / 已保存场景扫描

Select **Saved scenes** → **Enabled build settings** or **All Assets scenes**. The scanner reads saved text only, without loading scenes. Results identify the asset, serialized object ID and line number. Binary or unsupported scenes may be skipped; a skipped item makes the report incomplete. If a scene is also scanned live, its disk copy is omitted. This feature does not save pending scene changes or run scene scripts. See the smoke-test checklist for validation.

### Editor features / 编辑器功能

| Feature | Scope |
| --- | --- |
| Missing scripts | Prefab assets under Assets and currently open scenes, including inactive children |
| Saved scene script audit | Optional: enabled EditorBuildSettings scenes or all scenes under Assets, inspected on disk without opening them |
| Possible broken references | Serialized component object references with a nonzero instance ID and no resolved object |
| Locate findings | Select a live scene object or its source prefab asset |
| Filter and export | Search results, paginate and export local JSON |
| Build guard | Optional per-project local preference; fails builds when processed build scenes contain missing scripts |

The scanner does not open other scenes or modify assets. The optional saved-scene audit only recognizes supported Unity text YAML class-114 script reference records; it cannot verify every missing component, prefab override, compiled type or binary scene. Open-scene and prefab scans remain the more complete checks for loaded objects. Unrecognized formats are reported as skipped where detected. Build-settings scope uses enabled EditorBuildSettings scenes under Assets; Unity 6 custom build profiles are not separately enumerated. ScriptableObject assets are not covered. Reference findings may require manual verification. A cancelled or failed scan is incomplete. Large scans can temporarily occupy the editor main thread. Build guard is off by default and does not block builds for heuristic reference findings.

**Validation status:** source preview, not yet compiled or exercised in a real Unity editor in this environment. See [manual smoke test](docs/unity-smoke-test.md) before relying on the build guard. Report reproducible problems with your Unity version and minimal test project; do not upload private project data.

## Python CLI — v0.2.0

面向 Unity 开发团队的只读资源检查工具。适合提交前、资源迁移后、合并分支后进行检查；不会自动修改 Unity 文件。

## 能发现什么？

| 问题 | 示例 |
|---|---|
| 缺失或孤立 .meta | 复制模型或文件夹时漏掉了元数据 |
| 无效或重复 GUID | 两个资源使用同一个 GUID |
| 疑似断开的资源引用 | 文本序列化场景或 Prefab 引用了未找到的外部 GUID |
| GUID 变化 | 同一路径资源重新生成了 .meta，可能导致旧引用失效 |

## 快速开始

Python 3.10+，无需第三方依赖。下载仓库，在终端运行：

```sh
python unity_meta_audit.py "D:/MyUnityProject/Assets"
python unity_meta_audit.py "D:/MyUnityProject/Assets" --json
python unity_meta_audit.py --version
```

### 检查场景、Prefab、材质的资源引用

在 Unity 中使用 Edit > Project Settings > Editor > Asset Serialization > Force Text，并确保待扫描资源已经以文本格式保存。完成资源导入后执行：

```sh
python unity_meta_audit.py "D:/MyUnityProject/Assets" --references --external-root "D:/MyUnityProject/Library/PackageCache" --json
```

如果不存在 PackageCache，请去掉该参数。可重复使用 --external-root 指向已安装依赖包或本地 Packages 目录；--allow-guid 可以添加已确认存在的外部 GUID。JSON 报告包含资源相对路径、行号和 GUID，可在 Unity 中定位问题。

注意：unresolved_reference 表示疑似问题，不代表已确认丢失。未扫描的依赖包、特殊 Unity 内置资源、生成资源等可能产生误报。工具仅检查受支持扩展名的文本序列化文件中的常见单行 PPtr 格式，无法检查二进制资源、fileID 对应的子对象、动态加载路径或所有 YAML 变体。

### 比较资源迁移前后的 GUID

在项目健康时保存基准（Windows PowerShell 7 或 Bash）：

```sh
python unity_meta_audit.py "D:/MyUnityProject/Assets" --snapshot > baseline.json
python unity_meta_audit.py "D:/MyUnityProject/Assets" --baseline baseline.json
```

基准文件请放在 Assets 目录外。快照仅在元数据检查通过时输出；同一路径 GUID 变化会报告，正常移动、删除和新增文件不会单独报告。不要把包含内部资源路径的快照上传到公共仓库。

### 自动化与返回码

- 0：没有发现问题
- 1：发现诊断项（包括疑似断开引用）
- 2：参数、基准文件或扫描读取错误（单个资产读取失败也可能作为诊断项返回 1）

```sh
python -m unittest discover -s tests -v
```

仓库包含 GitHub Actions 自动测试。隐藏路径、以 ~ 结尾的路径、扫描目录中的符号链接不纳入审计。此工具不替代 Unity 编辑器内的依赖检查和人工验证，也不会重写 GUID。

## 参与贡献

请提交最小可复现示例、Unity 版本、运行命令及预期结果。不要上传内部项目、商业素材或隐私数据。本项目仍处于早期阶段，欢迎真实使用反馈。

MIT License.
