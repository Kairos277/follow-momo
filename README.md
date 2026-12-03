# 跟喵走 · FollowMomo

原生 Windows 桌面演示/标注工具：全屏透明蒙层、挖洞高亮、时间线播放、文字提示、闪烁圆环与录制标记。

- 纯 **.NET Framework 4.8 + WinForms**，不需要 Electron / Node / Python；
- 运行时只需要 Windows 10/11 自带的 .NET Framework；
- 界面为浅色磨砂玻璃风格，支持托盘、快捷键、时间线、喵数参数、录制与自检。

> 这是本机可运行的交付版本；界面截图在 `docs/`，用户说明见 [新手必读.md](新手必读.md)。
>
> **第一次从 GitHub 使用？** 请看 [从点开链接到开始使用：新手安装指南](安装指南-从GitHub下载.md)。

## 第一次使用（GitHub 新手）

1. 打开仓库右侧 **Releases（发行版）**；
2. 下载最新版本的 `FollowMomo-v0.1.0-windows.zip`；
3. 解压到普通文件夹；
4. 双击 `FollowMomo.exe`，开始使用。

不要点绿色 **Code → Download ZIP** 当安装包，那个是源码，不是可直接运行的发行版。

详细图文步骤见 [安装指南](安装指南-从GitHub下载.md)。

![控制台](docs/panel-console.png)

| 蒙层示例 1 | 蒙层示例 2 |
| --- | --- |
| ![示例 1](docs/preview-step1.png) | ![示例 2](docs/preview-step2.png) |

时间设置：

![时间设置](docs/time-edit-dialog.png)

## 快速开始

1. 双击 `启动跟喵走.bat`（首次会自动编译）；
2. 也可以先双击 `build.bat`，再运行 `FollowMomo.exe`；
3. 编译依赖 Windows 自带的 `csc.exe`，首次编译约数秒；
4. 不需要联网或安装额外运行库。
5. 示例足迹在 `samples/library/`，首次使用可复制到 `config/library/`；发布包已自带示例。

命令行参数：

```text
FollowMomo.exe                          正常启动
FollowMomo.exe 我的配置.json            使用指定配置文件启动
FollowMomo.exe --selftest docs          渲染自检图片到 docs/
SPOTLIGHT_NO_PANEL=1                    只显示蒙层，不自动弹出控制台
```

## 主要功能

- 大喵足迹卡片库：新建、复制、重命名、删除、置顶、封面；
- 喵步时间线：新增、删除、拖动排序、行内改文字、改时间和间隔；
- 全屏选框：自动识别窗口/控件，支持矩形、圆角、椭圆；
- 播放：播放/暂停、上一步/下一步、循环、重播；
- 播放时悬浮圆形「退出播放」按钮，点击立即停止并恢复控制台；
- 喵数参数：多行参数、复制/粘贴/撤销/恢复、已复制标记；
- 录制：按 F7 记录出现时刻，只更新时间，不覆盖原有样式；
- 托盘：显示/隐藏蒙层、暂停/继续、打开主面板、开机自启动、退出；
- 单实例：重复启动会前置已有窗口，不会创建第二个托盘图标。

## 数据与隐私

- 用户配置、封面截图、运行时日志位于本地 `config/` 与 `运行日志.txt`；
- 这些文件包含个人桌面内容，**不要提交到 GitHub**（仓库已用 `.gitignore` 排除）；
- 详细说明见 [PRIVACY.md](PRIVACY.md)；
- 录制功能可能调用可选的 `input-interval-recorder` 工具，详见 [录制读秒说明](docs/录制读秒-精确计时接入说明.md)。

## 开发

```bat
build.bat
FollowMomo.exe --selftest docs
```

源码在 `src/`，图标在 `icons/`，应用图标为 `catpaw.ico`，示例配置在 `samples/`。

## 版本与发布

- [CHANGELOG.md](CHANGELOG.md)
- [质量审计与测试记录](docs/质量审计与测试记录-20261202.md)
- [GitHub 上架待办清单](docs/GitHub上架待办清单.md)
- [功能演示视频脚本](docs/功能演示视频脚本.md)\n- [发布记录 v0.1.0](docs/发布记录-v0.1.0.md)

## 许可证

本项目使用 MIT 许可证，见 [LICENSE](LICENSE)。第三方图标、示例内容和可选依赖的授权请按各自说明确认。

## 说明

- 屏幕截取/选框相关功能需要当前 Windows 会话有可用的交互桌面；
- 自动化/远程会话下若出现“句柄无效”，属于系统截屏限制，不是配置数据损坏。



