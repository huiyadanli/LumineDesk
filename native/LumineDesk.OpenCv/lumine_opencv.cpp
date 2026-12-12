#include <opencv2/core.hpp>
#include <opencv2/imgcodecs.hpp>
#include <opencv2/imgproc.hpp>
#include <cstdint>
#include <cstdio>
#include <exception>
#include <new>
#include <vector>

// ABI 仅传递固定宽度整数、地址和 size_t；不向托管侧暴露任何 C++ 对象。
#define LD_EXPORT extern "C" __declspec(dllexport)

/// 每个工作区只由一个调用者持有；编码和签名各有独立工作区。
struct Workspace
{
    cv::Mat resized;                    // 复用缩放后的 BGRA。
    cv::Mat bgr;                        // 复用编码用 BGR。
    cv::Mat thumbnail;                  // 复用签名缩略图。
    std::vector<std::uint8_t> jpeg;     // 编码结果在下次编码前有效。
    char error[2048]{};                 // 错误文本在当前工作区下次调用前有效。
};

/// 捕获全部原生异常，禁止 C++ 异常穿过 P/Invoke 边界。
template<typename Action>
int guarded(Workspace* workspace, Action action) noexcept
{
    if (!workspace)
        return -1;
    workspace->error[0] = '\0';
    try
    {
        action();
        return 0;
    }
    catch (const std::exception& error)
    {
        std::snprintf(workspace->error, sizeof(workspace->error), "%s", error.what());
    }
    catch (...)
    {
        std::snprintf(workspace->error, sizeof(workspace->error), "Unknown OpenCV failure");
    }
    return -1;
}

/// 包装截图缓冲，不复制像素；步长保留截图器的行填充。
cv::Mat wrap(const std::uint8_t* pixels, int width, int height, std::size_t stride)
{
    CV_Assert(pixels && width > 0 && height > 0 && stride >= static_cast<std::size_t>(width) * 4);
    return cv::Mat(height, width, CV_8UC4, const_cast<std::uint8_t*>(pixels), stride);
}

/// 创建复用工作区；失败时返回空句柄，由托管层报告内存不足。
LD_EXPORT Workspace* ld_cv_create() noexcept
{
    try { return new Workspace(); }
    catch (...) { return nullptr; }
}

/// 释放工作区及其全部 OpenCV 缓冲。
LD_EXPORT void ld_cv_destroy(Workspace* workspace) noexcept
{
    delete workspace;
}

/// 读取当前工作区的错误信息；调用者须在持锁期间复制字符串。
LD_EXPORT const char* ld_cv_error(Workspace* workspace) noexcept
{
    return workspace ? workspace->error : "Invalid OpenCV workspace";
}

/// 原版 process_frame：按需线性缩放，再移除 Alpha；返回借用的 BGR 像素供编码和金标验证。
LD_EXPORT int ld_cv_preprocess(Workspace* workspace, const std::uint8_t* pixels,
    int width, int height, std::size_t stride, int target_width, int target_height,
    const std::uint8_t** output, std::size_t* output_stride) noexcept
{
    return guarded(workspace, [&]
    {
        CV_Assert(output && output_stride && target_width > 0 && target_height > 0);
        const auto source = wrap(pixels, width, height, stride);
        if (width != target_width || height != target_height)
        {
            cv::resize(source, workspace->resized, cv::Size(target_width, target_height), 0, 0, cv::INTER_LINEAR);
            cv::cvtColor(workspace->resized, workspace->bgr, cv::COLOR_BGRA2BGR);
        }
        else
        {
            cv::cvtColor(source, workspace->bgr, cv::COLOR_BGRA2BGR);
        }
        *output = workspace->bgr.data;
        *output_stride = workspace->bgr.step;
    });
}

/// 使用 OpenCV 默认 JPEG 参数（质量 95、4:2:0）；输出地址由工作区拥有。
LD_EXPORT int ld_cv_encode(Workspace* workspace, const std::uint8_t** output, int* length) noexcept
{
    return guarded(workspace, [&]
    {
        CV_Assert(output && length && !workspace->bgr.empty());
        if (!cv::imencode(".jpg", workspace->bgr, workspace->jpeg))
            CV_Error(cv::Error::StsError, "Failed to JPEG-encode captured frame");
        CV_Assert(workspace->jpeg.size() <= INT32_MAX);
        *output = workspace->jpeg.data();
        *length = static_cast<int>(workspace->jpeg.size());
    });
}

/// OpenCV 负责区域插值；只保留原版 int(mean(BGR)) 的业务归约，不重写图像算法。
LD_EXPORT int ld_cv_signature(Workspace* workspace, const std::uint8_t* pixels,
    int width, int height, std::size_t stride, int* output, int output_length) noexcept
{
    return guarded(workspace, [&]
    {
        constexpr int signature_width = 20;
        constexpr int signature_height = 12;
        CV_Assert(output && output_length == signature_width * signature_height);
        const auto source = wrap(pixels, width, height, stride);
        cv::resize(source, workspace->thumbnail, cv::Size(signature_width, signature_height), 0, 0, cv::INTER_AREA);
        for (int y = 0; y < signature_height; ++y)
        {
            const auto row = workspace->thumbnail.ptr<cv::Vec4b>(y);
            for (int x = 0; x < signature_width; ++x)
                output[y * signature_width + x] = (row[x][0] + row[x][1] + row[x][2]) / 3;
        }
    });
}
