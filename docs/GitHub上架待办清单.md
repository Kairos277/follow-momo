# GitHub 上架前待办清单

## 本次已完成的准备工作

- [x] 添加 MIT 许可证（版权人暂写 `FollowMomo contributors`，可改为你的名字）
- [x] README、隐私说明、CHANGELOG、新手说明
- [x] `.gitignore`：排除 config、exe、日志、备份、自检产物
- [x] 示例配置 `samples/`（不含个人封面）
- [x] Windows GitHub Actions 编译 + 自检 workflow
- [x] Issue 模板、PR 模板
- [x] 功能演示视频脚本
- [x] 本地 Git 初始提交与 `v0.1.0` 标签
- [x] Release 压缩包和 SHA-256 校验文件（本地 `release/`）

## 仍需账号或人工完成

- [ ] 在 GitHub 创建空仓库并添加上传地址
- [ ] 确认版权人名称并替换 LICENSE 中的占位
- [ ] 真正执行 `git push` 和 GitHub Release 上传
- [ ] 在 GitHub Actions 实际跑一次并检查自检 artifact
- [ ] 在实体 Windows 10/11 标准用户环境人工验收
- [ ] 多显示器、DPI、托盘、真实录制端到端检查
- [ ] 决定是否做代码签名（避免 SmartScreen 警告）
- [ ] 发布前再确认仓库中没有 config、封面或日志

## 1. 仓库与许可证

- [ ] 确认代码许可证（个人建议 MIT；如含第三方资源需逐项确认授权）
- [ ] 补充 `LICENSE`
- [ ] 确认 `input-interval-recorder` 等可选依赖的许可证与分发方式
- [ ] 确认图标、示例截图、示例配置的版权与可再分发范围
- [ ] 不把本机 `config/`、`运行日志.txt`、封面截图、个人路径上传
- [ ] 首次提交前确认没有被 Git 跟踪的用户数据或密钥

## 2. README 与页面

- [ ] 使用本目录 README 作为首页说明
- [ ] 放 3～5 张真实截图/GIF（启动、选框、时间线、录制、托盘）
- [ ] 写清楚系统要求：Windows 10/11、.NET Framework 4.8、仅 Windows
- [ ] 写清楚构建命令与运行命令
- [ ] 写清楚默认快捷键 F7/Esc 和可配置项
- [ ] 写清楚隐私：会截取屏幕、读取点击/键盘标记，不联网上传
- [ ] 说明自动化/远程桌面下截屏可能失败

## 3. 发布包

- [ ] 提供 Release 压缩包：`FollowMomo.exe`、`icons/`、`catpaw.ico`、`build.bat`、示例配置
- [ ] 不要把个人 `config/library` 和封面照片打进 zip
- [ ] 为发布包生成 SHA-256 校验值
- [ ] 打 tag（例如 `v0.1.0`）
- [ ] 写 Release notes（新增、修复、已知限制）

## 4. 自动化

- [ ] 添加 Windows GitHub Actions：安装 .NET Framework/csc 环境并执行 `build.bat`
- [ ] CI 中运行 `FollowMomo.exe --selftest docs`
- [ ] 上传 selftest 产物作为 artifact，便于回归检查
- [ ] 加一个最小配置解析/写入测试脚本
- [ ] 配置 Issue 模板和 Pull Request 模板

## 5. 质量与发布检查

- [ ] 在实体 Windows 10/11、标准用户权限下重新手工验收
- [ ] 多显示器、125%/150% DPI 下检查选框和悬浮按钮
- [ ] 验证托盘图标显示/折叠策略与单实例
- [ ] 验证录制 F7、Esc、鼠标点击自动退出
- [ ] 验证三个功能回归：换封面立即刷新、播放退出按钮、录制仅改出现时刻
- [ ] 检查 SmartScreen/杀毒误报并考虑代码签名

## 6. 维护

- [ ] 建立 CHANGELOG
- [ ] 给配置格式加版本号/迁移说明
- [ ] 把历史 QA 文档标记为历史或移至 `docs/archive/`
