# MirrorDesk · Windows 多台 iPhone 镜像工作台

**0.2.0 · Windows x64 实验版**。双击 MirrorDesk.exe 默认打开单台 iPhone 蓝牙键鼠面板。手机画面仍需在手机上看。真机配对、键鼠响应、稳定并发数和真实投屏尚未验证。无需手机端 App 即可尝试当前蓝牙路径，后续投屏方案仍待决定。

[第一台 iPhone 使用说明与蓝牙计数](docs/first-phone.md) · [Windows 构建与下载](https://github.com/Hionbu/MirrorDesk/actions/workflows/windows.yml)

在最近一次成功的 Windows 构建页面下载 MirrorDesk-win-x64，解压并核对 SHA256.txt。当前应用未签名。WinRT 目标为 Windows 10 2004 及以上 x64，Windows 11 x64。默认不广播、不发送输入，不提供后台自动控制。

### 可选的四台模拟演示

1. 把整个工程解压到同一目录。用近期桌面版 Edge 或 Chrome 打开根目录的 [index.html](index.html)。保留旁边的 `src` 文件夹。模拟界面无需安装依赖、启动服务、联网或连接手机。
2. 首次显示三台模拟在线、一台离线。点 04 的「重新连接」，观察在线数变为 4。点某台卡片选中它，蓝框与底部编号应一致。双击画面或点「放大」切换单台，右侧列表可换机。
3. 点「开始模拟控制」。两项模拟确认都勾选后才可进入。鼠标移动、按下、拖动、方向键与 Enter 仅改变本地圆点。**不采集文本，不向任何设备发送输入。**
4. 点红色「停止控制」或按 Esc。切换设备或视图、失焦、页面隐藏、所选设备断线也会停止。重连后需要重新确认。电源图标模拟断线，离线时的 × 移除模拟设备。可添加第 5 台。刷新后恢复初始状态。
5. 浏览器版「置顶」尝试打开只读画中画小窗，依赖[浏览器窗口能力](https://developer.chrome.com/docs/web-platform/document-picture-in-picture/)。Windows 版使用单台视图和 WPF 窗口置顶。仍需实机确认置顶行为。

所有锁屏图形由代码绘制，显示电脑时钟。屏幕与状态均为模拟数据。首次打开后若只见空白，请先确认完整解压并使用支持现代 JavaScript 和 CSS 容器单位的浏览器。

### Windows 桌面交付

建议在开发机上构建，离线目标机只运行经过验证的产物。工程采用 .NET 10 WPF 和 WebView2。页面文件嵌入程序，模拟界面不需要本机 HTTP 服务。默认 x64 是开发选择，ARM64 和 x86 尚未覆盖。

**构建机**需 Windows x64、[.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10) 及可用的 NuGet 依赖。工程固定 [Microsoft.Web.WebView2 1.0.4129.50](https://www.nuget.org/packages/Microsoft.Web.WebView2/1.0.4129.50)。在项目根目录的命令提示符运行以下命令。

```bat
dotnet --version
windows\build.cmd
```

**预期输出**为 `windows\bin\package\win-x64\MirrorDesk.exe`。按[微软单文件发布说明](https://learn.microsoft.com/dotnet/core/deploying/single-file)配置了自包含发布和本机库解包。首次验收要将 exe 单独放到空目录运行，确认加载器与嵌入资源均可用。若存在必需的旁文件，应先解决发布问题，不能把该构建当作单文件版交付。

**离线运行机**检查「设置 → 应用 → 已安装的应用」中的 Microsoft Edge WebView2 Runtime。若列表不可见，可按[微软运行时检测与离线分发说明](https://learn.microsoft.com/microsoft-edge/webview2/concepts/distribution)核实。运行时独立于 .NET 自包含发布。确实缺少时，需另行准备经核验的微软官方离线安装包并获得安装许可。程序不自行安装或下载。WebView2 使用当前用户的 `%LOCALAPPDATA%\MirrorDesk\WebView2`，单文件启动可能解包到临时目录。

**只有构建机也必须离线时**，先在联网的同架构 Windows 开发机、同版 SDK 和同版源码上运行 `windows\prepare-feed.cmd`。把生成的 `windows\packages` 整个文件夹连同源码复制到已准备好同版 SDK 的离线构建机，执行 `windows\build.cmd offline`。该分支仅指定本地包源，离线还原关闭 NuGet 在线审计，应在联网准备阶段完成依赖审查。源码包不附 SDK、运行时或 NuGet 包。常规构建已在 Windows CI 上运行，离线包源流程待实测。

### 开发与验证

在根目录用 Node.js 22 或更新版本执行下列命令。测试仅用内置模块，无需 npm。

```sh
node --test tests/sessions.test.cjs tests/package.test.cjs
```

| 文件 | 职责 |
| --- | --- |
| [src/sessions.js](src/sessions.js) | 会话标识、连接代次、断线清理、单台模拟控制、坐标换算 |
| [src/mock.js](src/mock.js) | 可替换的模拟画面源，每台独立计时与取消 |
| [src/ui.js](src/ui.js) | 选中、布局、授权演练、失焦停止与置顶请求 |
| [src/art.js](src/art.js) 和 [src/style.css](src/style.css) | 独立绘制的锁屏、图标与响应式界面 |
| [windows/PhoneWindow.xaml.cs](windows/PhoneWindow.xaml.cs) | 单台窗口、前台触控板、键盘、停止与授权确认 |
| [windows/PhoneLink.cs](windows/PhoneLink.cs) | BLE 外设检测、GATT 服务、订阅统计、按目标发送 |
| [windows/InputReports.cs](windows/InputReports.cs) | HID 报告描述、鼠标与键盘编码 |
| [windows/Program.cs](windows/Program.cs) | WPF 窗口、嵌入资源、置顶和失焦通知 |
| [设计记录](docs/design.md) | 接口边界、未决选择和后续接入约束 |
| [验证清单](docs/validation.md) | 当前测试结果、Windows 验收与单台到多台真机验证顺序 |

从本目录继续开发即可。所有源文件独立编写，未读取、复制或修改旧工程。
