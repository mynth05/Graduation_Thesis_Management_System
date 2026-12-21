"""Chạy MySQL và Kestrel tạm trên loopback, không kết nối dịch vụ MySQL đang dùng."""
import base64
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
test = "--test" in sys.argv
openssl = shutil.which("openssl") or r"C:\Program Files\Git\usr\bin\openssl.exe"
sp.run(["node", "frontend/assets.mjs"], check=True)
sp.run(["dotnet", "build", "backend/ThesisManagement.API", "-v:q"], check=True)
with tempfile.TemporaryDirectory(prefix="gtms-") as folder:
    work = Path(folder)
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
            url = "https://localhost:7259"
            app = dict(os.environ, ASPNETCORE_ENVIRONMENT="Development", DOTNET_ENVIRONMENT="Development",
                       ASPNETCORE_URLS=url, Kestrel__Certificates__Default__Path=str(cert),
                       Kestrel__Certificates__Default__KeyPath=str(key),
                       ConnectionStrings__Thesis=f"Server=127.0.0.1;Port={port};Database=gtms_demo;"
                           f"User ID=gtms_demo;Password={app_key};SslMode=Required;Pooling=false",
                       Authentication__AllowedEmailDomains__0="campus.test", Rounds__DefaultCapacity="5",
                       Jwt__SigningKey=base64.b64encode(secrets.token_bytes(32)).decode(),
                       GTMS_DEMO_PASSWORD=password, Logging__LogLevel__Default="Warning")
            server = sp.Popen(["dotnet", "bin/Debug/net10.0/ThesisManagement.API.dll", "--demo-local"],
                              cwd=root / "backend/ThesisManagement.API", env=app)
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
                server.wait()
        except KeyboardInterrupt:
            pass
        finally:
            if server and server.poll() is None:
                server.terminate()
                server.wait(timeout=15)
            if db.poll() is None:
                sp.run(["mysqladmin"] + cli + ["shutdown"], env=env, stderr=sp.DEVNULL)
                db.wait(timeout=30)
