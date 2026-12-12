<#
.SYNOPSIS
    裁剪编译 Windows x64 OpenCV，并复制到项目的本地原生引用目录。
.DESCRIPTION
    需要 Visual Studio C++ 桌面开发工具（含 CMake / Ninja）和 Windows SDK。
    只构建 core、imgproc、imgcodecs 与 JPEG；固定源码及 NASM 的 SHA-256。
    运行时静态链接，不要求用户另装 VC++ 运行库。重复执行会复用下载和构建缓存。
.PARAMETER Jobs
    最大并行编译数，默认最多 8 个，避免本机或 CI 在 LTCG 编译时耗尽内存。
#>
param([ValidateRange(1, 64)][int] $Jobs = [Math]::Min(8, [Environment]::ProcessorCount))

$ErrorActionPreference = 'Stop'
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$cache = Join-Path $repo 'artifacts/opencv-cache'
$native = Join-Path $repo 'native/LumineDesk.OpenCv'
$output = Join-Path $native 'runtimes/win-x64/native'
$version = '4.14.0'
$env:VSLANG = '1033'

# 已安装的 VS 提供编译器、CMake、Ninja 和 SDK；环境变化只作用于当前脚本进程。
$vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio/Installer/vswhere.exe'
if (-not (Test-Path -LiteralPath $vswhere)) { throw '请安装 Visual Studio C++ 桌面开发工具。' }
$vs = & $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if (-not $vs) { throw '找不到 MSVC x64 编译器，请安装 Visual Studio C++ 桌面开发工具。' }
& (Join-Path $vs 'Common7/Tools/Launch-VsDevShell.ps1') -Arch amd64 -HostArch amd64 -SkipAutomaticLocation | Out-Host
$cmakeRoot = Join-Path $vs 'Common7/IDE/CommonExtensions/Microsoft/CMake'
$cmake = Join-Path $cmakeRoot 'CMake/bin/cmake.exe'
$env:PATH = (Join-Path $cmakeRoot 'Ninja') + ';' + $env:PATH
if (-not (Test-Path -LiteralPath $cmake)) { throw '请在 Visual Studio Installer 中安装适用于 Windows 的 C++ CMake 工具。' }
New-Item -ItemType Directory -Force -Path $cache, $output | Out-Null

# 先验证已有缓存；下载被中断或内容变化时失败，不把错误内容当源码使用。
function Get-VerifiedArchive([string] $Name, [string] $Url, [string] $Sha256) {
    $archive = Join-Path $cache $Name
    if (-not (Test-Path -LiteralPath $archive)) {
        Invoke-WebRequest -Uri $Url -OutFile $archive
    }
    if ((Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash -ne $Sha256) {
        throw "下载文件校验失败：$archive。请删除该文件后重试。"
    }
    return $archive
}

$opencvArchive = Get-VerifiedArchive "opencv-$version.zip" "https://codeload.github.com/opencv/opencv/zip/refs/tags/$version" '831375584FF7A680CBB4EFBB242CF949D14A37A3C37CB029C503672FE035ABB6'
$nasmArchive = Get-VerifiedArchive 'nasm-2.16.03-win64.zip' 'https://www.nasm.us/pub/nasm/releasebuilds/2.16.03/win64/nasm-2.16.03-win64.zip' '3EE4782247BCB874378D02F7EAB4E294A84D3D15F3F6EE2DE2F47A46AA7226E6'
$source = Join-Path $cache "opencv-$version"
$nasmDir = Join-Path $cache 'nasm-2.16.03'
if (-not (Test-Path -LiteralPath (Join-Path $source 'CMakeLists.txt'))) { Expand-Archive -LiteralPath $opencvArchive -DestinationPath $cache -Force }
if (-not (Test-Path -LiteralPath (Join-Path $nasmDir 'nasm.exe'))) { Expand-Archive -LiteralPath $nasmArchive -DestinationPath $cache -Force }
# 上游 BMP 注册没有 CMake 开关；补丁仅裁剪编解码器注册，不修改图像算法。
$patch = Join-Path $native 'jpeg-only.patch'
$codecSource = Join-Path $source 'modules/imgcodecs/src/loadsave.cpp'
if (-not (Select-String -LiteralPath $codecSource -Pattern 'LUMINE_OPENCV_JPEG_ONLY' -Quiet)) {
    git -C $source apply --check $patch
    if ($LASTEXITCODE -ne 0) { throw 'OpenCV JPEG-only 补丁校验失败。' }
    git -C $source apply $patch
    if ($LASTEXITCODE -ne 0) { throw 'OpenCV JPEG-only 补丁应用失败。' }
}
git -C $source apply --reverse --check $patch
if ($LASTEXITCODE -ne 0) { throw '缓存中的 OpenCV 补丁与当前文件不一致，请重新解压源码后重试。' }
$build = Join-Path $cache 'build-win-x64'

& $cmake -S $native -B $build -G Ninja '-DCMAKE_BUILD_TYPE=Release' "-DOPENCV_SOURCE_DIR=$source" "-DCMAKE_ASM_NASM_COMPILER=$nasmDir/nasm.exe"
if ($LASTEXITCODE -ne 0) { throw "OpenCV 配置失败：$LASTEXITCODE" }
if (-not (Select-String -LiteralPath (Join-Path $build 'opencv/3rdparty/libjpeg-turbo/jconfig.h') -Pattern '^#define WITH_SIMD 1' -Quiet)) {
    throw 'libjpeg-turbo 没有启用 SIMD，请检查 NASM 配置。'
}
& $cmake --build $build --target LumineDesk.OpenCv --parallel $Jobs
if ($LASTEXITCODE -ne 0) { throw "OpenCV 编译失败：$LASTEXITCODE" }

$dll = Join-Path $output 'LumineDesk.OpenCv.dll'
Copy-Item -LiteralPath (Join-Path $build 'bin/LumineDesk.OpenCv.dll') -Destination $dll -Force
# 静态链接的第三方许可证随原生库一起进入构建和发布目录。
Copy-Item -LiteralPath (Join-Path $source 'LICENSE') -Destination (Join-Path $output 'OpenCV-LICENSE.txt') -Force
Copy-Item -LiteralPath (Join-Path $source '3rdparty/libjpeg-turbo/LICENSE.md') -Destination (Join-Path $output 'libjpeg-turbo-LICENSE.txt') -Force
Copy-Item -LiteralPath (Join-Path $source '3rdparty/libjpeg-turbo/README.ijg') -Destination (Join-Path $output 'libjpeg-turbo-README.ijg.txt') -Force
Copy-Item -LiteralPath (Join-Path $source '3rdparty/zlib/LICENSE') -Destination (Join-Path $output 'zlib-LICENSE.txt') -Force
# core 的 SoftFloat / FDLIBM 带独立 BSD 许可，保留上游完整声明。
$softfloat = [IO.File]::ReadAllText((Join-Path $source 'modules/core/src/softfloat.cpp'))
$softfloatNotice = $softfloat.Substring(0, $softfloat.IndexOf('#include'))
[IO.File]::WriteAllText((Join-Path $output 'SoftFloat-NOTICE.txt'), $softfloatNotice, [Text.UTF8Encoding]::new($false))
$manifest = [ordered]@{
    opencv = $version
    modules = @('core', 'imgproc', 'imgcodecs')
    codecs = @('JPEG')
    jpeg_decoder = $false
    libjpeg_turbo = '3.1.2'
    source_sha256 = (Get-FileHash -LiteralPath $opencvArchive -Algorithm SHA256).Hash.ToLowerInvariant()
    architecture = 'win-x64'
    runtime = 'static MSVC CRT'
    sha256 = (Get-FileHash -LiteralPath $dll -Algorithm SHA256).Hash.ToLowerInvariant()
    bytes = (Get-Item -LiteralPath $dll).Length
}
[IO.File]::WriteAllText((Join-Path $output 'build-info.json'), ($manifest | ConvertTo-Json), [Text.UTF8Encoding]::new($false))
Write-Host "OpenCV 原生库：$dll（$([math]::Round($manifest.bytes / 1MB, 2)) MiB）"
