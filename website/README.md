# doablestack.com

The static website for DoableStack, served by Nginx. Plain HTML and one stylesheet: no build step.

| File | URL |
|---|---|
| `index.html` | https://doablestack.com/ |
| `privacy-2026-12-20.html` | https://doablestack.com/privacy-2026-12-20.html, the policy as it took effect on that date |
| `privacy` | https://doablestack.com/privacy, a symlink to the current policy |
| `style.css` | the stylesheet, light and dark |

## A new version of the privacy policy

Each version keeps its own dated page, so a link to an old version keeps working.

1. Change `PRIVACY.md` in the repository root, the source of the policy, and its *Last updated* date.
2. Copy the newest `privacy-YYYY-MM-DD.html` to one with today's date and put the new text in it.
3. Point the symlink at it: `ln -sfn privacy-YYYY-MM-DD.html privacy`.

Make the symlink on Linux. On Windows, Git checks a symlink out as a small text file unless symlinks are enabled, so deploy from a Linux checkout.

## Nginx

The symlink has no file extension, so Nginx needs to be told it is HTML:

```nginx
server {
    server_name doablestack.com;
    root /var/www/doablestack.com;   # the contents of website/
    index index.html;
    autoindex off;

    location = /privacy {
        default_type text/html;
        charset utf-8;
    }
    location / {
        charset utf-8;
        try_files $uri $uri/ =404;
    }
    location = /README.md { return 404; }
    # TLS (listen 443 ssl, certificates) as in the server's other sites.
}
```

`disable_symlinks` must stay `off` (the default) for `/privacy` to work.

## Deploying

Copy the folder with the symlink kept as a symlink, for example from Linux:

```sh
rsync -av --delete --exclude README.md website/ user@server:/var/www/doablestack.com/
```

## Logo

The site has no logo yet: the DoStack logos are being redone for the DoableStack name. Add the new one to the
`header` of each page and as a favicon when it is ready.
