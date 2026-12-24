"""Chạy MySQL và Kestrel tạm trên loopback, không kết nối dịch vụ MySQL đang dùng."""
import base64
import json
import os
from pathlib import Path
import secrets
import shutil
import socket
import subprocess as sp
import sys
import tempfile
import time
import ssl
import urllib.request

root = Path(__file__).resolve().parents[1]
os.chdir(root)
# Chỉ thay đổi môi trường của tiến trình này và các tiến trình con.
scratch = root / ".local-demo"
scratch.mkdir(exist_ok=True)
stop = scratch / "stop"
if "--stop" in sys.argv:
    stop.touch()
    sys.exit(0)

for name in ("TEMP", "TMP", "TMPDIR"):
    os.environ[name] = str(scratch)
tempfile.tempdir = str(scratch)
portable = "--portable" in sys.argv
if portable:
    output = root / "app"
    executable = output / "ThesisManagement.API.exe"
    if not executable.is_file() or not (output / "wwwroot/index.html").is_file():
        sys.exit("Thiếu ứng dụng. Hãy giải nén đầy đủ gói demo.")
    if "--verify" in sys.argv:
        sys.exit("Chỉ chạy --verify từ thư mục mã nguồn.")
else:
    required = json.loads((root / "global.json").read_text(encoding="utf-8-sig"))["sdk"]["version"]
    candidates = [Path(r"D:\DevTools\dotnet\dotnet.exe")]
    if os.environ.get("DOTNET_ROOT"):
        candidates.append(Path(os.environ["DOTNET_ROOT"]) / "dotnet.exe")
    if shutil.which("dotnet"):
        candidates.append(Path(shutil.which("dotnet")))
    for exe in candidates:
        if not exe.is_file():
            continue
        result = sp.run([exe, "--version"], capture_output=True, text=True)
        if result.returncode == 0 and result.stdout.strip() == required:
            os.environ["DOTNET_ROOT"] = str(exe.parent)
            os.environ["PATH"] = str(exe.parent) + os.pathsep + os.environ["PATH"]
            print(f"SDK {required} · {exe}", flush=True)
            break
    else:
        sys.exit(f"Cần SDK {required} theo global.json. Hãy kiểm tra DOTNET_ROOT.")
    packages = Path(r"D:\DevTools\NuGet\packages")
    if packages.is_dir():
        os.environ["NUGET_PACKAGES"] = str(packages)

verify = "--verify" in sys.argv
test = "--test" in sys.argv or verify
if not portable and not (root / "frontend/node_modules/bootstrap").exists():
    sys.exit("Chạy npm.cmd ci --prefix frontend --ignore-scripts trước khi mở demo.")
with socket.socket() as probe:
    try:
        probe.bind(("127.0.0.1", 7259))
    except OSError:
        sys.exit("Cổng 7259 đang bận. Dừng phiên demo cũ trước khi chạy.")
if not test:
    stop.unlink(missing_ok=True)
openssl = shutil.which("openssl") or r"C:\Program Files\Git\usr\bin\openssl.exe"
for tool in ("mysqld", "mysql", "mysqladmin", openssl):
    if not shutil.which(tool):
        sys.exit(f"Không tìm thấy {tool}. Kiểm tra PATH theo hướng dẫn demo.")
if not portable:
    sp.run(["node", "frontend/assets.mjs"], check=True)
with tempfile.TemporaryDirectory(prefix="gtms-", dir=scratch) as folder:
    work = Path(folder)
    if not portable:
        output = work / "api"
    if verify:
        sp.run([exe, "build", "backend", "-v:q"], check=True)
        design = dict(os.environ, ConnectionStrings__Thesis="Server=127.0.0.1;Database=gtms_design;SslMode=Required")
        sp.run([exe, "ef", "migrations", "has-pending-model-changes", "--no-build",
                "--project", "ThesisManagement.Infrastructure"], cwd=root / "backend", env=design, check=True)
    if not portable:
        sp.run([exe, "build", "backend/ThesisManagement.API", "-o", output, "-v:q"], check=True)
    with socket.socket() as sock:
        sock.bind(("127.0.0.1", 0))
        port = sock.getsockname()[1]
    if port == 3306:
        raise RuntimeError("Chạy lại để chọn cổng MySQL khác.")
    secret = secrets.token_hex(32)
    app_key = secrets.token_hex(32)
    password = secrets.token_hex(12) + "aA!2"
    init = work / "init.sql"
    init.write_text(
        f"ALTER USER 'root'@'localhost' IDENTIFIED BY '{secret}';\n"
        "CREATE DATABASE gtms_demo CHARACTER SET utf8mb4;\n"
        f"CREATE USER 'gtms_demo'@'localhost' IDENTIFIED BY '{app_key}';\n"
        "GRANT ALL ON gtms_demo.* TO 'gtms_demo'@'localhost';\n")
    cert, key = work / "localhost.crt", work / "localhost.key"
    sp.run([openssl, "req", "-x509", "-newkey", "rsa:2048", "-nodes", "-days", "1",
            "-keyout", key, "-out", cert, "-subj", "/CN=localhost",
            "-addext", "subjectAltName=DNS:localhost"], check=True, stderr=sp.DEVNULL)
    args = ["mysqld", "--no-defaults", "--basedir=" + str(Path(shutil.which("mysqld")).parent.parent),
            "--datadir=" + str(work / "mysql"), "--bind-address=127.0.0.1", "--skip-log-bin",
            "--mysqlx=OFF", f"--port={port}", "--secure-file-priv=NULL", "--local-infile=OFF", "--console"]
    cli = ["--no-defaults", "--protocol=TCP", "--host=127.0.0.1", f"--port={port}", "--user=root"]
    env = dict(os.environ, MYSQL_PWD=secret)
    with open(work / "mysql.log", "w") as log:
        sp.run(args + ["--initialize-insecure"], stdout=log, stderr=log, check=True)
        db = sp.Popen(args + ["--init-file=" + str(init)], stdout=log, stderr=log)
        server = None
        try:
            for _ in range(60):
                if db.poll() is not None:
                    raise RuntimeError("MySQL demo không khởi động được.")
                if not sp.run(["mysql"] + cli + ["-e", "SELECT VERSION(),@@port"], env=env,
                              stderr=sp.DEVNULL).returncode:
                    break
                time.sleep(1)
            else:
                raise RuntimeError("MySQL demo chưa sẵn sàng.")
            init.unlink()
            if verify:
                connection = f"Server=127.0.0.1;Port={port};User ID=root;Password={secret};SslMode=Required;Pooling=false"
                sp.run([exe, "test", "backend", "--no-build"], check=True,
                       env=dict(os.environ, THESIS_TEST_MYSQL=connection))
            url = "https://localhost:7259"
            app = dict(os.environ, ASPNETCORE_ENVIRONMENT="Development", DOTNET_ENVIRONMENT="Development",
                       ASPNETCORE_URLS=url, Kestrel__Certificates__Default__Path=str(cert),
                       Kestrel__Certificates__Default__KeyPath=str(key),
                       ConnectionStrings__Thesis=f"Server=127.0.0.1;Port={port};Database=gtms_demo;"
                           f"User ID=gtms_demo;Password={app_key};SslMode=Required;Pooling=false",
                       Authentication__AllowedEmailDomains__0="campus.test", Rounds__DefaultCapacity="5",
                       Jwt__SigningKey=base64.b64encode(secrets.token_bytes(32)).decode(),
                       GTMS_DEMO_PASSWORD=password, Logging__LogLevel__Default="Warning")
            command = [executable] if portable else [exe, output / "ThesisManagement.API.dll"]
            app["DOTNET_BUNDLE_EXTRACT_BASE_DIR"] = str(work / "runtime")
            server = sp.Popen([*command, "--demo-local"],
                              cwd=output if portable else root / "backend/ThesisManagement.API", env=app)
            context = ssl.create_default_context(cafile=str(cert))
            for _ in range(60):
                if server.poll() is not None:
                    raise RuntimeError("API demo đã dừng.")
                try:
                    with urllib.request.urlopen(url, context=context, timeout=3) as response:
                        if response.status == 200:
                            break
                except OSError:
                    time.sleep(1)
            else:
                raise RuntimeError("Không tải được giao diện localhost.")
            if test:
                sp.run(["node", "frontend/smoke.mjs"], check=True,
                       env=dict(os.environ, GTMS_DEMO_PASSWORD=password))
            else:
                print(url, "student@campus.test, lecturer@campus.test, admin@campus.test")
                print("Mật khẩu tạm cho bản demo trên máy này", password, flush=True)
                while server.poll() is None and not stop.exists():
                    time.sleep(1)
                stop.unlink(missing_ok=True)
        except KeyboardInterrupt:
            pass
        finally:
            if server and server.poll() is None:
                server.terminate()
                server.wait(timeout=15)
            if db.poll() is None:
                sp.run(["mysqladmin"] + cli + ["shutdown"], env=env, stderr=sp.DEVNULL)
                db.wait(timeout=30)
