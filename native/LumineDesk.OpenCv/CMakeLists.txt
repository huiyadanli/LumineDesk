cmake_minimum_required(VERSION 3.25)
project(LumineDeskOpenCv LANGUAGES C CXX)

# 只链接实际使用的 OpenCV 模块；构建目录及上游源码由 build-opencv.ps1 管理。
if(NOT WIN32 OR NOT CMAKE_SIZEOF_VOID_P EQUAL 8)
    message(FATAL_ERROR "LumineDesk.OpenCv requires Windows x64")
endif()
if(NOT DEFINED OPENCV_SOURCE_DIR)
    message(FATAL_ERROR "Pass OPENCV_SOURCE_DIR or run build/build-opencv.ps1")
endif()

set(CMAKE_MSVC_RUNTIME_LIBRARY MultiThreaded)
set(BUILD_WITH_STATIC_CRT ON CACHE BOOL "" FORCE)
set(BUILD_SHARED_LIBS OFF CACHE BOOL "" FORCE)
set(BUILD_LIST core,imgproc,imgcodecs CACHE STRING "" FORCE)
set(BUILD_TESTS OFF CACHE BOOL "" FORCE)
set(BUILD_PERF_TESTS OFF CACHE BOOL "" FORCE)
set(BUILD_EXAMPLES OFF CACHE BOOL "" FORCE)
set(BUILD_opencv_apps OFF CACHE BOOL "" FORCE)
set(BUILD_JAVA OFF CACHE BOOL "" FORCE)
set(BUILD_opencv_python2 OFF CACHE BOOL "" FORCE)
set(BUILD_opencv_python3 OFF CACHE BOOL "" FORCE)
set(BUILD_DOCS OFF CACHE BOOL "" FORCE)
set(ENABLE_PRECOMPILED_HEADERS OFF CACHE BOOL "" FORCE)
set(ENABLE_LTO ON CACHE BOOL "" FORCE)
set(CPU_BASELINE SSE2 CACHE STRING "" FORCE)
set(CPU_DISPATCH SSE4_1,SSE4_2,AVX,AVX2 CACHE STRING "" FORCE)

# JPEG 使用上游自带的 libjpeg-turbo，并保留 NASM SIMD；其他外部能力全部关闭。
set(WITH_JPEG ON CACHE BOOL "" FORCE)
set(BUILD_JPEG ON CACHE BOOL "" FORCE)
set(ENABLE_LIBJPEG_TURBO_SIMD ON CACHE BOOL "" FORCE)
foreach(feature IPP IPP_IW OPENCL OPENCLAMDBLAS OPENCLAMDFFT ITT TBB OPENMP
        FFMPEG GSTREAMER MSMF DSHOW VFW WIN32UI GTK QT OPENGL VTK
        PNG TIFF WEBP OPENJPEG JASPER OPENEXR AVIF JPEGXL SPNG GDCM GDAL
        IMGCODEC_HDR IMGCODEC_SUNRASTER IMGCODEC_PXM IMGCODEC_PFM IMGCODEC_GIF)
    set(WITH_${feature} OFF CACHE BOOL "" FORCE)
endforeach()
foreach(feature DIRECTX DIRECTML EIGEN LAPACK PROTOBUF FLATBUFFERS ADE OBSENSOR OPENCL_D3D11_NV)
    set(WITH_${feature} OFF CACHE BOOL "" FORCE)
endforeach()
set(OPENCV_ENABLE_NONFREE OFF CACHE BOOL "" FORCE)
set(OPENCV_ENABLE_MEMALIGN ON CACHE BOOL "" FORCE)
set(OPENCV_TRACE OFF CACHE BOOL "" FORCE)

# 函数级链接和 LTCG 移除模块内没有使用的算法，避免分发整个 OpenCV 运行时。
add_compile_options("$<$<COMPILE_LANGUAGE:C,CXX>:/Gy>" "$<$<COMPILE_LANGUAGE:C,CXX>:/Gw>")
add_subdirectory("${OPENCV_SOURCE_DIR}" opencv EXCLUDE_FROM_ALL)
# 配合 jpeg-only.patch 去掉上游无开关的 BMP 注册和不使用的 JPEG 解码器。
target_compile_definitions(opencv_imgcodecs PRIVATE LUMINE_OPENCV_JPEG_ONLY)
add_library(LumineDesk.OpenCv SHARED lumine_opencv.cpp)
target_compile_features(LumineDesk.OpenCv PRIVATE cxx_std_17)
target_compile_options(LumineDesk.OpenCv PRIVATE /utf-8 /O2 /GL)
target_link_options(LumineDesk.OpenCv PRIVATE /LTCG /OPT:REF /OPT:ICF)
target_link_libraries(LumineDesk.OpenCv PRIVATE opencv_core opencv_imgproc opencv_imgcodecs)
target_include_directories(LumineDesk.OpenCv PRIVATE
    "${OPENCV_SOURCE_DIR}/modules/core/include"
    "${OPENCV_SOURCE_DIR}/modules/imgproc/include"
    "${OPENCV_SOURCE_DIR}/modules/imgcodecs/include"
    "${CMAKE_CURRENT_BINARY_DIR}")
set_target_properties(LumineDesk.OpenCv PROPERTIES
    RUNTIME_OUTPUT_DIRECTORY "${CMAKE_CURRENT_BINARY_DIR}/bin")
