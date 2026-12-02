# LibVLC runtime

Studio and standalone GAF include the unmodified native libraries and plugins from
VideoLAN.LibVLC.Windows 3.0.24. These remain separate, replaceable files under
`libvlc/<architecture>/`; retain the complete matching plugins directory.

Copyright belongs to VideoLAN and the respective contributors and dependencies.
The official NuGet package declares LGPL-2.1-or-later. Its license text is included
as `COPYING.LIB`, copied from the upstream VLC 3.0.24 source. Individual dependencies
retain their upstream licenses. Gondwana's MIT license does not replace them.

- Binary package: https://www.nuget.org/packages/VideoLAN.LibVLC.Windows/3.0.24
- Package build sources: https://code.videolan.org/videolan/libvlc-nuget
- Matching VLC source: https://download.videolan.org/videolan/vlc/3.0.24/vlc-3.0.24.tar.xz
- Source and dependency build recipes: https://code.videolan.org/videolan/vlc/-/tree/3.0.24/contrib
- Upstream license: https://github.com/videolan/vlc/blob/3.0.24/COPYING.LIB

LibVLCSharp 3.10.2 is the managed binding, distributed under LGPL-2.1-or-later:
https://code.videolan.org/videolan/LibVLCSharp
