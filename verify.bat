@echo off
setlocal

dotnet build PicZipVu.sln -v q -nologo > build_log.txt
if %errorlevel% neq 0 (
    echo [ERROR] Build failed. See build_log.txt for details.
    exit /b %errorlevel%
)
del build_log.txt

dotnet test PicZipVu.sln -v q -nologo > test_log.txt
if %errorlevel% neq 0 (
    echo [ERROR] Tests failed. See test_log.txt for details.
    exit /b %errorlevel%
)
del test_log.txt

echo [SUCCESS] Verify passed.
exit /b 0
