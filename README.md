# SHIFT! 应用桌面

SHIFT! 是一款 Windows 全屏应用启动器。界面设计参考了 **《女神异闻录5 皇家版》（Persona 5 Royal，简称 P5R）** 的视觉风格，将红黑剪报排版、选中项反白和斜切转场融入桌面操作。

把常用软件和文件夹拖进不同的功能页，随时启动、搜索和重排。所有布局都保存在启动器里，Windows 桌面的图标和文件保持原位。

> 本项目由开发者独立制作，与 ATLUS 和 SEGA 无官方关联。

**[下载 Windows x64 版](https://github.com/wanxin353/ShiftDesk/releases/latest)** · [使用说明](docs/guide.md) · [从源码构建](#从源码构建)

![SHIFT! v1.1 全屏应用桌面与底部任务栏，窗口标题为演示数据](docs/taskbar.png)

## 文件搜索

按 **Ctrl + F** 查找本机文件和文件夹，或点击紧凑底栏上的放大镜。输入 `设计 *.pdf` 查找文件名含「设计」的 PDF，输入 `ext:c;h` 筛选源文件和头文件。也可以按磁盘、文件或文件夹筛选。

![SHIFT! 文件搜索，窗口标题和文件路径为演示数据](docs/files.png)

按 `Enter` 打开，`Ctrl + Enter` 在资源管理器中定位，`Ctrl + Shift + C` 复制路径。`Ctrl + K` 仍然只搜启动器入口。

首次搜索时并行扫描本机固定磁盘，结果会逐步出现。后续先读本地缓存，再核对变化。无需安装 Everything、启动额外服务或授予管理员权限。搜索仅使用名称和路径，跳过无权访问的目录和目录链接。[查看支持的语法、索引范围与缓存位置](docs/guide.md#文件搜索)。

关闭搜索或把启动器切到后台约 10 秒后，SHIFT! 会释放已完成扫描的内存索引。磁盘缓存保留，下次搜索时自动加载。短暂切换窗口后可以直接接着搜。

## 全屏切换窗口

SHIFT! 启动时默认全屏。点击底部任务栏可以切换到已打开的窗口，已最小化的窗口会自动还原。同一应用的不同窗口分别显示。

切换到其他应用后，底栏会缩到 Windows 原本为任务栏预留的位置，当前窗口用红色标出。点击左侧 **SHIFT!** 或在底栏上右键即可返回启动器。点击右侧 **系统栏** 可以恢复 Windows 任务栏，当前应用保持在前台。

![SHIFT! v1.1.1 切换到其他应用后的紧凑底栏，示例窗口](docs/compact.png)

最小化或退出启动器时，底栏会收起。检测到其他应用进入无边框全屏时，底栏也会暂时让出画面。若要在打开应用后继续使用底栏，请保持「打开后最小化」关闭。SHIFT! 不更改系统任务栏设置。

窗口较多时，在底栏滚动鼠标滚轮，或点击左下角的 **运行中** [按标题查找窗口](docs/windows.png)。按 `F11` 可切回显示 Windows 任务栏的工作区。上图使用示例窗口标题，[查看原版预览](docs/preview.png)。

## 快速开始

1. 从 [Releases](https://github.com/wanxin353/ShiftDesk/releases/latest) 下载 Windows x64 压缩包，解压后双击 `ShiftDesk.exe`。需要 64 位 Windows 10 或 11 和 Microsoft Edge WebView2 运行时。
2. 首次启动时，SHIFT! 会读取桌面、开始菜单中的快捷方式、常用文件夹和部分 Windows 打包应用，按名称初步分类。你看到的图标和数量取决于本机环境。
3. 把图标拖到左侧页名即可换页。进入 **设置 → 功能页面** 可以新建、重命名和排序，进入 **设置 → 应用分配** 可以批量移动入口。

新安装的软件会在下次启动时扫描。运行期间想立即更新，可点 **设置 → 应用分配 → 重新扫描**。也可以通过 **添加** 手动选择本机 `.exe`、`.lnk` 或文件夹。

## 操作

| 输入 | 功能 |
| --- | --- |
| 左键单击 | 打开应用、文件夹或进入页面 |
| 鼠标右键 | 关闭弹层、清除搜索或返回上一层 |
| `Ctrl + K` | 搜索所有功能页 |
| `Ctrl + F` | 搜索本机文件和文件夹 |
| 方向键、`Enter`、空格 | 选择、打开或重新分配图标 |
| `Page Up` / `Page Down` | 切换功能页 |
| `F11` | 在全屏自定义任务栏和 Windows 工作区之间切换 |
| `Esc` | 退出启动器，已打开的应用继续运行 |

在 **设置 → 偏好设置** 可以切换网格或列表视图、关闭音效、减少转场动效，也可以让启动器在打开应用后自动最小化。

## 本地数据

界面、转场和合成音效均可离线运行。正式版只在本地使用窗口标题和图标，窗口清单不会写入布局配置。布局、偏好和手动添加的路径保存在当前用户的 `%LOCALAPPDATA%\ShiftDesk` 目录中。程序不会替换 Windows 资源管理器，也不会自行设置开机启动。

## 从源码构建

项目使用 C#、WinForms 和 WebView2。请在装有 .NET Framework 4.x 编译器的 64 位 Windows 上，从仓库根目录运行 PowerShell。

```powershell
git clone https://github.com/wanxin353/ShiftDesk.git
cd ShiftDesk
.\build.ps1
.\ShiftDesk.exe
```

首次构建会从 NuGet 下载并校验 Microsoft.Web.WebView2 1.0.2903.40。已有解压版 SDK 时，可通过 `.\build.ps1 -Sdk 'D:\SDK\WebView2'` 指定目录。前端资源和所需的 SDK 组件会嵌入可执行文件，运行时仍需 WebView2 Runtime。

```powershell
# 构建独立的界面测试版本
.\build.ps1 -Check
.\ShiftCheck.exe
```

测试版拦截应用启动请求，读取本机应用并将报告和截图写入 `qa-data`，其中可能出现窗口标题。这些文件含本机信息，已通过 `.gitignore` 排除。正式发布版未经数字签名。

## 项目结构

| 文件 | 用途 |
| --- | --- |
| `Boot.cs`、`Desk.cs` | 启动、窗口控制、WebView2 与本机消息通信 |
| `Catalog.cs`、`Icons.cs` | 索引入口、读取图标、启动应用 |
| `FileIndex.cs`、`PackedNames.cs`、`FileQuery.cs`、`FilePane.cs` | 并行扫描、紧凑索引、缓存、文件名匹配和结果操作 |
| `files.js`、`files.css` | 文件搜索、筛选、翻页和快捷键 |
| `DockWindow.cs`、`WindowTasks.cs`、`taskbar.js`、`taskbar.css` | 枚举窗口、绘制全屏任务栏、还原与切换窗口 |
| `index.html`、`style.css`、`app.js` | 界面、搜索、功能页和拖拽布局 |
| `cut.js`、`fx.js` | 剪纸转场与合成音效 |
| `build.ps1` | 构建正式版或测试版 |

WebView2 SDK 的许可和第三方声明见 [WebView2-LICENSE.txt](WebView2-LICENSE.txt)。
