import os
from pathlib import Path
import re
import shutil
import socket
import subprocess
import sys
import threading
import time
import urllib.error
import urllib.request


def run(*args):
    subprocess.run(args, check=True)


def wait_ready(timeout=20):
    deadline = time.monotonic() + timeout
    while time.monotonic() < deadline:
        try:
            with urllib.request.urlopen('http://127.0.0.1:8787/readyz', timeout=2) as response:
                if response.status == 200:
                    return
        except (urllib.error.URLError, TimeoutError):
            pass
        threading.Event().wait(min(0.2, max(0, deadline - time.monotonic())))
    raise RuntimeError('API did not become ready within the startup deadline')


def nginx_config(original):
    anchor = '\troot /var/www/pages.eli.gift/;'
    if original.count(anchor) != 1 or 'fg_cache_control' in original:
        raise ValueError('Unexpected nginx configuration; refusing replacement')
    pattern = r'(?ms)^location ~ (.+?) \{\n(.*?)^\}'
    compressed = []
    for match in re.finditer(pattern, original):
        expression, body = match.groups()
        if not re.search(r'add_header Content-Encoding (?:br|gzip);', body):
            continue
        if not expression.startswith('.+') or 'expires ' in body or 'Cache-Control' in body:
            raise ValueError('Unexpected compressed asset location')
        compressed.append('        location ~ ^/fg/' + expression + ' {\n'
                          + body + '    expires off;\n'
                          + '    add_header Cache-Control $fg_cache_control always;\n}\n')
    if len(compressed) != 6:
        raise ValueError('Expected six existing compressed asset locations')
    additions = '''
        if (-f $fg_maintenance_path) { return 503; }
        location = /fg { return 301 https://pages.eli.gift/fg/; }
        location ^~ /fg/api/ {
            expires off;
            add_header Cache-Control "no-store" always;
            proxy_pass http://127.0.0.1:8787/;
            proxy_http_version 1.1;
            proxy_set_header Host $host;
            proxy_set_header X-Real-IP $remote_addr;
            proxy_set_header X-Forwarded-For $remote_addr;
            proxy_set_header X-Forwarded-Proto https;
            proxy_set_header Connection "";
            proxy_cache off;
            proxy_hide_header Cache-Control;
            proxy_hide_header Expires;
            proxy_connect_timeout 5s;
            proxy_read_timeout 10s;
            client_max_body_size 16k;
        }
        location ~ ^/fg/(?:.*/)?\\. { return 404; }
        location /fg/ {
            expires off;
            add_header Cache-Control $fg_cache_control always;
            index index.html;
            autoindex off;
            try_files $uri $uri/ =404;
        }
'''
    return original.replace(anchor, anchor + '\n' + additions + ''.join(compressed))


def install():
    staging = Path.cwd()
    info = staging.stat()
    if (os.getuid() != 0 or staging.parent != Path('/root')
            or not re.fullmatch(r'fg-install-[A-Za-z0-9-]+', staging.name)
            or info.st_uid != 0 or info.st_mode & 0o777 != 0o700):
        raise ValueError('Run only from the dedicated root installation directory')
    attempt = Path('install.attempted')
    with attempt.open('x') as stream:
        stream.write('No automatic retries.\n')
    for name in ['/opt/fg-api', '/etc/fg-api', '/var/lib/fg-api', '/var/lib/fg-publish',
                 '/etc/systemd/system/fg-api.service', '/etc/nginx/conf.d/fg-cache.conf']:
        if os.path.lexists(name):
            raise ValueError('Initial installation expected absent path: ' + name)
    with socket.socket() as listener:
        listener.bind(('127.0.0.1', 8787))
    run('setpriv', '--reuid=1000', '--regid=1000', '--clear-groups', 'id')
    config = Path('/etc/nginx/sites-enabled/eli.gift.conf').resolve(strict=True)
    original = config.read_text()
    updated = nginx_config(original)
    shutil.copy2(config, 'eli.gift.conf.before')
    run('useradd', '--system', '--user-group', '--home-dir', '/var/lib/fg-api', '--shell', '/usr/sbin/nologin', 'fg-api')
    run('install', '-d', '-o', 'root', '-g', 'root', '-m', '0755', '/opt/fg-api')
    run('install', '-d', '-o', 'root', '-g', 'root', '-m', '0700', '/etc/fg-api')
    run('install', '-d', '-o', 'fg-api', '-g', 'fg-api', '-m', '0700', '/var/lib/fg-api')
    run('install', '-d', '-o', '1000', '-g', '1000', '-m', '0755', '/var/lib/fg-publish')
    run('install', '-o', 'root', '-g', 'root', '-m', '0755', 'fg-api', '/opt/fg-api/fg-api')
    run('install', '-o', 'root', '-g', 'root', '-m', '0644', 'publish_latest.py', '/opt/fg-api/publish_latest.py')
    run('install', '-o', 'root', '-g', 'root', '-m', '0600', 'environment.example', '/etc/fg-api/environment')
    run('install', '-o', 'root', '-g', 'root', '-m', '0644', 'fg-api.service', '/etc/systemd/system/fg-api.service')
    run('setpriv', '--reuid=1000', '--regid=1000', '--clear-groups', 'python3', '-c',
        'import sys; sys.path.insert(0,"/opt/fg-api"); import publish_latest as p; '
        'p.safe_path(p.TARGET, trusted=True); p.validate_tree(p.TARGET, destination=True); '
        'marker=p.TARGET/p.MARKER; marker.open("x").write(p.MARKER_CONTENT); marker.chmod(0o644); p.validate_target()')
    maps = '''map $uri $fg_cache_control {
    default "";
    ~^/fg/Build/ "no-cache, must-revalidate";
    ~^/fg(?:/|$) "no-store";
}
map $uri $fg_maintenance_path {
    default "";
    ~^/fg(?:/|$) /var/lib/fg-publish/maintenance;
}
'''
    Path('/etc/nginx/conf.d/fg-cache.conf').write_text(maps)
    config.write_text(updated)
    run('nginx', '-t')
    run('systemctl', 'daemon-reload')
    run('systemctl', 'enable', '--now', 'fg-api.service')
    wait_ready()
    run('systemctl', 'reload', 'nginx')
    run('systemctl', 'is-active', 'fg-api.service')
    run('systemctl', 'is-enabled', 'fg-api.service')
    run('curl', '--fail', '--silent', '--show-error', '--max-time', '10', 'http://127.0.0.1:8787/readyz')
    run('curl', '--fail', '--silent', '--show-error', '--max-time', '10', '-H', 'Host: pages.eli.gift', 'http://127.0.0.1/fg/api/readyz')
    Path('install.completed').write_text('API and proxy installed.\n')
    print('INSTALL COMPLETE', flush=True)


if __name__ == '__main__':
    if sys.argv[1:] != ['--authorized-initial-install']:
        raise SystemExit('Explicit initial installation flag required')
    install()
