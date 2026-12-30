# Súčasti tretích strán

## SharpCompress 0.50.12 (súčasť aplikácie)

https://github.com/adamhathcock/sharpcompress – čítanie 7z, RAR, BZip2, XZ a Zstandard, zápis 7z.

The MIT License (MIT)

Copyright (c) Adam Hathcock

Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the "Software"), to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.

## libheif 1.23.5 a libde265 (súčasť aplikácie, heif.dll)

https://github.com/strukturag/libheif, https://github.com/strukturag/libde265 – čítanie fotiek HEIC a obrázkov AVIF. Licencia GNU LGPL verzia 3, celé znenie je v `licenses/LGPL-3.0.txt` a `licenses/GPL-3.0.txt`. Knižnica je nezmenená, z balíka NuGet PhotoSauce.NativeCodecs.Libheif 1.23.5-preview1 (https://github.com/saucecontrol/PhotoSauce), kde sú aj odkazy na zdrojové kódy. Inú verziu možno použiť po zmene balíka v `src/Finder.Core/Finder.Core.csproj` a zostavení cez `build.cmd`.

```
License notice for vcpkg
------------------------

Copyright (c) Microsoft Corporation. All rights reserved.
Licensed under the MIT License

Available at
https://github.com/microsoft/vcpkg/blob/master/LICENSE.txt

License notice for libheif
--------------------------

Copyright (c) 2017-2020 Struktur AG
Copyright (c) 2017-2023 Dirk Farin
Licensed under the GNU Lesser General Public License version 3.

Available at
https://github.com/strukturag/libheif/blob/master/COPYING
```

## Vzorky RAR v testoch (nie sú súčasťou aplikácie)

`tests/Finder.Core.Tests/Archives/*.rar` pochádzajú z projektu rarfile (https://github.com/markokr/rarfile):

Copyright (c) 2005-2024 Marko Kreen <markokr@gmail.com>

Permission to use, copy, modify, and/or distribute this software for any
purpose with or without fee is hereby granted, provided that the above
copyright notice and this permission notice appear in all copies.

THE SOFTWARE IS PROVIDED "AS IS" AND THE AUTHOR DISCLAIMS ALL WARRANTIES
WITH REGARD TO THIS SOFTWARE INCLUDING ALL IMPLIED WARRANTIES OF
MERCHANTABILITY AND FITNESS. IN NO EVENT SHALL THE AUTHOR BE LIABLE FOR
ANY SPECIAL, DIRECT, INDIRECT, OR CONSEQUENTIAL DAMAGES OR ANY DAMAGES
WHATSOEVER RESULTING FROM LOSS OF USE, DATA OR PROFITS, WHETHER IN AN
ACTION OF CONTRACT, NEGLIGENCE OR OTHER TORTIOUS ACTION, ARISING OUT OF
OR IN CONNECTION WITH THE USE OR PERFORMANCE OF THIS SOFTWARE.
