# LumineDesk 的裁剪版 OpenCV

缩放、BGRA→BGR、JPEG 和签名缩略图使用 OpenCV 4.14.0。这里的 C++ 文件只封装调用和工作区生命周期，图像算法使用上游实现。

在 Windows x64 安装 Visual Studio 的“使用 C++ 的桌面开发”（含 Windows SDK、CMake / Ninja），然后从仓库根目录运行：

```powershell
./build/build-opencv.ps1
dotnet test LumineDesk.slnx -c Release -nologo -tl:off
./build/publish.ps1
```

脚本固定 OpenCV 与 NASM 版本并验证 SHA-256，复用 `artifacts/opencv-cache` 中的下载、源码和编译结果。`-Jobs 4` 可限制并行数；增量编译前仍会校验下载文件。

只构建 `core / imgproc / imgcodecs`，保留 JPEG 与运行时 SIMD 分派，关闭 IPP、OpenCL、视频、GUI、其他可选图像格式、语言绑定和测试。静态链接 OpenCV、libjpeg-turbo 与 MSVC CRT，用 LTCG、函数级链接和未引用代码清除缩小单个 `LumineDesk.OpenCv.dll`，不需要安装 VC++ 运行库。

上游没有禁用 BMP 注册的 CMake 开关，`jpeg-only.patch` 仅为 BMP 注册和未使用的 JPEG 解码器注册增加编译开关；本构建只保留 JPEG 编码器。升级源码版本时若补丁不适用，脚本会立即失败。算法源码保持上游实现。

`runtimes/win-x64/native` 是项目实际引用的本地产物目录，包含 DLL、第三方许可证与 `build-info.json`（版本、模块、大小、产物 SHA-256）。这些文件可随仓库保存；修改 C++、编译选项或升级 OpenCV 后重新运行脚本。GitHub Actions 在测试和打包之前运行同一脚本。

Platform 项目将 DLL 传递到 App、测试与工具的输出目录。单文件发布将其嵌入 EXE，首次运行由 .NET 解压加载；许可证与构建清单放在包内 `ThirdParty/OpenCV`。缺少 DLL 时构建会提示运行脚本。

编码与签名各拥有独立原生工作区；截图数据包装为 Mat 而不复制，缩放图、BGR 图、签名缩略图与 JPEG 缓冲在会话内复用。工作区通过安全句柄管理，在会话结束时释放。所有 C ABI 都捕获原生异常，错误文本在持锁期间复制到托管异常。

测试保留独立的 OpenCvSharp 对照（仅测试依赖）以及 Python cv2 金标数据，比较预处理像素、JPEG 字节与签名，覆盖不同尺寸和并发调用。基准运行：

```powershell
dotnet run -c Release --project tools/LumineDesk.Bench
```

上游：[OpenCV 4.14.0 源码](https://github.com/opencv/opencv/tree/4.14.0)、[OpenCV 构建配置](https://docs.opencv.org/4.x/db/d05/tutorial_config_reference.html)。

This software is based in part on the work of the Independent JPEG Group.
