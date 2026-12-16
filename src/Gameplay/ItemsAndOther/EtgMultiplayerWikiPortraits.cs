using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // 角色卡使用 Wiki.gg 上的 Gungeon 角色头像（The_*_Icon / Paradox-avatar），
        // 不再把当前玩家的世界 sprite UV 当作“头像”。素材在构建时嵌入 DLL，运行时不联网，
        // 这样四个端看到的是同一份静态角色卡资源。
        private static class WikiSettlementPortraits
        {
            private static readonly Dictionary<int, string> data = new Dictionary<int, string>
            {
                { 0,
                    "iVBORw0KGgoAAAANSUhEUgAAAGYAAABmCAMAAAAOARRQAAAAAXNSR0IArs4c6QAAAC1QTFRF/////+WY8bVP/2Ug/yEEa2UnzisZ" +
                    "SUIPfAkAWwoAIR4DQgMALQIAFwEAAAAASvnuFQAAAWFJREFUeNrt2tGOgyAQhWHsyIoL+v6Pu8kYOLMOkuIlw3/ZCF8TKNpEN3tX" +
                    "5Hbup9auiqrExVqDMgiSKqKKYZVB1eXpMAwwZ+529f5QqkWi2wxDM5Ck12Yo98kR0Y7GZlDkMLIju8y1Ki8Nrqxo5EwwuTKyl2HC" +
                    "EHNtZUiK0bY+ESIywRDRwqWcZojThmXGcUWqLwwAGDojjMstHBGpPQ1gEdlksDCcenBB0pDfaTI4OsGgDOBK55wxBq25MjUMkUNg" +
                    "tGGBadxa2lLDSCkNyeycZAjVmVVEtYoxMsOVGdW2biWnvhnEDcnov7VSesOwMTiTA9OZ+uXjOTKEMJmyclqSgOTtMNWTcUWaQfLD" +
                    "4zgGZdDDYPRR0VNsmGD6I1UIYTK9xiE6z3MyLYAzxPTfcrQxmX4AScMAA6lzdvTLncgKoyUNtJlt27z3NhhIXYBmvPcbZ4BB/n/h" +
                    "6y5jXGa+mveuP7Ih44nkm0djAAAAAElFTkSuQmCC"
                },
                { 1,
                    "iVBORw0KGgoAAAANSUhEUgAAAGYAAABlCAMAAACIlWb+AAAAAXNSR0IArs4c6QAAAEVQTFRF/////+as/9ap8NwW8MIW4aVi7Y8p" +
                    "54EA4WKd7WEe/zVWv2MJz1Uc/zU1qVgJvzoANkrnsSsA2wkJcx8Ech8EMA8EAAAA1Z+I4AAAAeBJREFUeNrt2ttuwjAQRVHALqY1" +
                    "CS00+f9P7WhGPhpxlIv6OM5+QFFke0k1JDTidPS/SiullHNOWq31w1Vd4zj6KQdjjCwEwMdS0jpkfjSbg9hgDJLVFfN8Po2R450M" +
                    "S8zknAMzMnoYBpHo87+RjWRJ8heUsIyGXdnZ5XKhHaKCMrfbrWrMTNOEFdnADrFE7+loDEaDYYkZBMaCgcIzOWc5nufZM9I6Yx0M" +
                    "ImZDSlp4BjeYpIFBtkPrDOIbT0imlGIS7tAzJQykTUzGG2ab3Q9zau2UbKLNleMeGPw1MWeWFPvWvKQrkqGvU8tvT3ymNWu8SUvM" +
                    "m2EFZuTITvn5+Dz7aosZGLKRsmZsxk69NFwOELwlAGFLYKDYTEpJJMy8Xq/0n8ZitJHBmVfLrgj0zI5IArxUta4Ye9AJaU+DZgyC" +
                    "UUqJzSSNtmeXYYGBEZX51DzD0jRN5/M5aXLwbDFsABh5jc1AGjVcK5mx5OTKBRRSVAaSrG63HJMwf2h9URiD5wI9MPf73UtFkzmQ" +
                    "ECRmsOhMRWW8hK99JC32eDzwpbkrBhKWJmmVQf0xll93bK0YB/MmVc1LbMh4m94VwxK/rREbxsixvPbHbO+Q9auBgWT1wGCEzGFp" +
                    "6ZHKuhSXCfdLuz8sLVBVo011AgAAAABJRU5ErkJggg=="
                },
                { 2,
                    "iVBORw0KGgoAAAANSUhEUgAAAGYAAABmAgMAAABEsQzxAAAAAXNSR0IArs4c6QAAAAxQTFRF////9exRIV9dID8/7BFOogAAAFFJ" +
                    "REFUeNpjoDpg/o8d/CFb6tcqrGDFqNSo1KjUqBT1paaGIcTAXAqlloYiSYG4ZErR0oWhUXBxCJcSKYQVoaFwNaRKjabDUalRqeEl" +
                    "Rf32JgAp4RuLSj8T8gAAAABJRU5ErkJggg=="
                },
                { 5,
                    "iVBORw0KGgoAAAANSUhEUgAAAGYAAABmCAMAAAAOARRQAAAAAXNSR0IArs4c6QAAAE5QTFRF////4rtJ0qYMi4qKqXUG4EkjqWIG" +
                    "SXCKjkgDR0dHuhkAPTs7MTlhgxoAGyRPIyMjJhoAPgwAPQwAGRkZEBUxAQUNAgIXAgQLAQEXAAAASLJ4SQAAAaNJREFUeNrt2t1u" +
                    "gkAQhuGqBVtogSpIe/832sl8YfNlJ8uPns3ue0Rklsdkk1UT30rP1VHXF+q0P5NvhivMIYY7ZBSG22+MWmG4TSMfZky3CbORLfPQ" +
                    "Dnkw8mRgNBqk/Vj0RgMwao4ZGCctYChBGkBrNB5zyXSaTMBgjHusFg0DQC6ZaGOqqmpejj+fXDKRgYBF5IlqTDwPwz0TjGhNlS6M" +
                    "MZAtY/cmwXAs+WdwClSSYVYMOxMxknsGozRtjH0YDM43g+wj7BP5FpcRg8wO2U7pmPnVfDMdBUwywHZYiC+CkNwz1yXGDjHRDxJI" +
                    "cuGe4cKCn6Xv1WDwQmD5MIwxc0skt3hJkM7ns1cGbTOrWUYM3wyyhmVuJmaGYZBHT9q75pIJx1xnMkwyLIdR1/U8z5fLxTcDyWL7" +
                    "90bGGPjU2rbt+94lQ5+pG4GJgiF7UGv3+73XYBQGjVp0PgqDvZmmCRKSa5fMl7YijSFzXgDgRBqGQbBZy4QZqS4dgFnDiclS2CS5" +
                    "657hp+80Gk0uAiN3sUPyYmEYQACY+ViSV1rNF1P+mvdc/2vbzxsAQdPbAAAAAElFTkSuQmCC"
                },
                { 6,
                    "iVBORw0KGgoAAAANSUhEUgAAAGYAAABmCAMAAAAOARRQAAAAAXNSR0IArs4c6QAAAC1QTFRF////zW0wmkAHWTB8gyY8Zw8AMhZP" +
                    "Tw0CExJYDw5JDAw+BwcrBgYbBgYaAAAA6elcQQAAAZNJREFUeNrt2tFugzAMheEumReM077/464yypEbF8ayXcX8V10H+SpgXot6" +
                    "uxpLXqu1iuvLlLXnA3ltXVcRebimZLBubYkIM+ecuQXMMtis8yIw67pCyiYA1BJTKSVpRITXhDP0bG4GhgW8kVIChmcg2V0iMDCY" +
                    "uWOwlu3tk9GY7pQsy7JtnU4Hftsd3sQMvytpA9LGoFkZ/AIPMBYHwjrTM/YqdMbgZT03w+i/GBSAccYgU0qZnlm0ixk+N9t/GmoN" +
                    "MEWrtT60+RktpSSt8x61pDU9U2vFxwy/D5mwwZ5B2vyMhhXlXJYxq6P5GdxM2Q76eQBJ61Obnsk51xYO8U37NDnJMbpXEAYGpkDR" +
                    "uvtNe2P0Q/OTdG5GkBmdvoQcQ0T2xwgMa4b5Xf5FXEx30PeKxvi/9uHVcX2LSEzmGDsYE0EYZv5R8sDNFI1h5u7WAGnHjM8aAZkx" +
                    "Ce8LozBqgHHSqeIwmAJg/iIR0cVAOond7/cojIYpgOnppeO50BkRGH9uIOGe73OhPQwGM0/NXF/NG+sbt4DhvjVVLzUAAAAASUVO" +
                    "RK5CYII="
                },
                { 7,
                    "iVBORw0KGgoAAAANSUhEUgAAAGwAAABsCAMAAAC4uKf/AAAAAXNSR0IArs4c6QAAABVQTFRF////7q4A3kH4pSq7pCq7MAU4AAAA" +
                    "8b/LCgAAAQ1JREFUeNrt2sFqxDAMhOGm8uj9H7kgsLB3HFycbVnQ/Mco0XcJIQd/qXfl/5KwrEXfq4QdM1xrTdgZY3MtEsaSmW0Z" +
                    "9oS9SBvs3hOWUnYnITJKWErjoq209IpjNgRgxGzO3dETlrUIQxYx5tTSK4uh55H1WFp6wvI9dsoiljhhI8aRtMHSE8YJW2PUQwyA" +
                    "MMJOEibsc7BkhF1DftM1R1hUEgOQmEdLjEfChP0VdhpjAIQ9xAAIG7tWCdtiHEvClliM4acx5u7CDso9+SGuiZnZQ4//CcphvWPP" +
                    "5nJVEaxRiHJqc1spQ1QBQ88ovo4h+10VsLuHtxuR7W4rhXG8lONemMqYHURGDUwHjd/VDxA8xSnu/Hh5AAAAAElFTkSuQmCC"
                },
                { 8,
                    "iVBORw0KGgoAAAANSUhEUgAAAGwAAABsBAMAAAB9SEr+AAAAAXNSR0IArs4c6QAAABVQTFRF/////9R5/80A32QAszcAISMmAAAA" +
                    "uxuMxQAAAJhJREFUeNrt2DsOgzAQRdGkSOo4O4iRNxCzg1ipEej1FMj7XwIGxMcCRAeDeLcc6VQeuZjbOXp6Xzkb+uqmj1Kvdn5X" +
                    "6q2jEmtT50MlGRkZGRkZGRkZ2SpDtsQMhDD0xayfF8ey7QcAoBMpDEDEDAYpkT3QJo8ZhKarjFzvyvhzkZGRiWQh1/WzC6Vu7O/J" +
                    "ZozLdT12jmN0DZuBnqcXILkfAAAAAElFTkSuQmCC"
                },
                { 9,
                    "iVBORw0KGgoAAAANSUhEUgAAAGIAAABiCAYAAACrpQYOAAAN/0lEQVR4nO1dyXHkvA7+xvVHIx4Ry6TQOT2n4FhwlNLxO2CnqN4X" +
                    "2T2osqWWKIoiiB0k/wD4xi8AAoAGYCYQGGgEzAAaAzOBweAjz566R3doo9UzetfHfV6xE5j1MxuBZ/lcxvFOtjLUXaNhudHdvlQt" +
                    "m585htQ/1PDN80ZLfxjQ6ldFQR6RW0dgTQUMpbIMDUJxIKU6LdsIpIPAyqzfs27bB8/XUMQ+qWjd7QC0C3lYZg1jxKSnmn77bPcZ" +
                    "eSDTbCyQ9Dop2yRHwgqpAEAN38DP+6ON80uepe58fJ++0fQ4uBd1UDlu399sL535AeeWew0yLkdCdGzfyev7fcfSN7XUwQ2b14Ee" +
                    "IRvtvuZj9oEk+1C6DiFt3dnDUdu6e91v6o7b1/FNjVbvib+2v5F+/qjG9yXtj46sHU7d/eG72qBz+45tcR+oFNK/c9W++1DEixDS" +
                    "1izlYkRu1BPn/SjOlJgRk8tRQVwvNxxJ9Z0/jyJGnXorEq3DxgipHe6/m52TUkNFTunw9L6QHVH3B7VTCt0+wXX8ln+d9wwAYO7M" +
                    "uAZkDZ+KIcZyp0HO9J08pxpMhU3tIbMxQMDMflWe818ArrYjXg+mq4shdd5g4u6cwOCmxznr+dDr+kxTZFgHmpHWtK6W6nWE6Nvm" +
                    "9N6WzblqpfxYihC4re0MqB8qGXJNkTFzZ7xRQoyW106nbNAZctIAt2uYGVyoRVpBAP5AeOFbQrWigwUJpZB0cOse8muOFkFUM4T0" +
                    "Do10TR2Q4RKJOj6CFz4T9sEO3RWhv1xCNAKBXBYAdiSlkv5aUIU7+VpClFNEPib5gbemiOgo8/44RRjrmQi0aPEJwLL2nQp743AC" +
                    "NjgLIi8RCI6yCVEAPqjtY3Q+GyxmQY1csPr/5DHFBNCkz0wHQcikfTZFbQY8Z52LgzIMCa5goGhYH+a3fzfglpkyIRhOHakhWoUF" +
                    "HYxlTQCMWpIb3Ad2Ulv96EjR5yxwhbMo4hqK2T+VZSvB+Xwj1Zog7GUJHk+NQUUoD77RYxRYC/WeIhwZby4jqBFoyjQR7OjzSyIY" +
                    "DOCg5SiFXnkOS4AXVBkBhHYEoCIBVT6k6y/Sml4PzvfzNdWKVlzCBHAT28HtgsVkDSrfnzfYExDqK+IZBvDfdkj9t4OK04XBs9gN" +
                    "BxfKcl+ENYWdkBRd+FmWKWYnQDrfEYKiUQVFsCc7vK3WJKqouC1cBQXg4vmvsqR0NcpCBPWUw57VEncKaKnjV5Siz+GdtaZZ+Dv7" +
                    "KFcZMatTb1btqFX5ASs9sSIT0fFzYlVAlRXZQi82hPua3pMiGIw8CE3vZ2cjqpI6S4kn3aK2JzPbMqEOrOVBS3V4vwtzu4EiLkPg" +
                    "8dJ7GQxhC3vHJQHtHt/FSoktLjJEWZprR4aARE9JaHM+x00UcRkCj5d+NHs89xu5OPryIC3dNkWdBBRhbHGLEMhayv1KrBSUXSxX" +
                    "2hHV9nzsU48GglrDk1jN3AD+Uk0KZm+EPwoLi/2xMHgiMfpU6GbRTdA4xZwQ0B3D4wv8oUbf7yqwgUCEj9CJwMtnaEipnJ1RA2gi" +
                    "MeZM3GdZkjUlpxApWyzsVO6HWdb3p6pwd1v9xpLWFtahHQBwQgJQENHpVhhQRPhlM2X8OMv6OBKulnaufgqbIY059PUJizrIvQnA" +
                    "lOIPuQUuqBNiFNmUvbEIT+3Hb7Ksr/sSVTu100x9FQfgwdHh/N9c3wvUxYHEdvRe9iVBx7wbdVIbzz1F7MSOeFUrzJADgE+w+5Qw" +
                    "JWefggeJIEEjoQiItuT2gxmIVIT42nYITepGO+K+cEkrLkXa6fJhX1dHR1fKo3SKFEPMDI9Xs2VqNKuPQoXNHlh9TkqdLSMu+fTH" +
                    "S51tpI3ffB6Sk8+oe8KUzM+vT3zOLK4RsyUmRDpNC0bmT2aHn7E3d6Mr0nC2jLhkvL5S6lz65jXijOfzEgjJX6RRCBluk1CGaF4h" +
                    "S8xgoxa/jRry3AgzBhnAf5SmOb0frL/bXYDJgzpWmlnY0xSj2rnBIloVuzsEMaevsx/Y3OD7Q8I+lAc4j9+icHINyoT4wY7ddacy" +
                    "qykZi2ZZ79CO2MnAsGwMdW+Yv3UtBaBxCQJPSj2L3pkqNdV0BZSrZ8mIvaHqKdAZXJRCqDQhWdYQvxM42NCU3OJIyLC0HXMq6v+X" +
                    "+Jr26fobAeF/f40ORl4nsw6qEGYIS+Ipnvt0x6CXQM+cnigjkq//B4ClW4a74yBCGARaFBnJpmAIlRCgLEooxK8BKEhogTrCU2XE" +
                    "dSgYt+45be4UTc/wc1mgMW2epDNpShRhMsKuua2h9c41KfMGX9OzO+P01TFcaYd3oU2zHxgMWjRWsdhvi1Vo8UnbmCgiJ56ZuM99" +
                    "fxcZ8XP4/iVAOGjACIm9uM6kVMAL3LAzSsEi992HtQCYP1FCR10i8g+LR2zDvQcDAZpeGY46R0MDDhOBFwJN4vIobCmpsa4ZWe6r" +
                    "Z4pzEdtvH6G7BiwNM4N1vCWnuRtxicBRDQqVJ/doWe8HjkoXs5oz21K3hiUv86Jxjtn8U7CSSelV1kSg79cHhx4rZe5Zu9UV6fni" +
                    "TzLWZJNZPM1Gn8sMqaclsSNejoTqkXwE3LN271ibI4F0hFLEHFkgYjMkMzBNTrGgktgRD54fcc7Tl8YXdgEzg7/iZ0km6OZ+sweA" +
                    "GDnJgACfa/FrtKZXAHkGeZILqaO5sWpdnLpezyyZABah20nM+j7w5G+xaJ3aEsZq4j5g4dPs4CHNq40YBp3WmvaGpuPtea68Y4hW" +
                    "xFPyvML0owgWWXTO9SbLNE+OwJO+pteL8gr3ac/9hlf4lnLtoRvVtQaCQQEoMe5/MuJGqMHUQIE4+ijNJo1yNKkHd2LgC0C7ccbQ" +
                    "3tjWNXDrNzgltDT6bSHFbl61Rftg/imQ+5xumh9x+ZP7Q90trC5YTF3dpqw80NQ3pUJZXOOkUT3Rsrjx7/M1vcoTXFyDKePbwqzi" +
                    "xQ1vbhHw8059TcfpZn/KhVECax5Tng3kycdKDQDEhb7k1Q5emMVx7K3HO3N/A8fdeHlOhLo2JHYRIl3iFfaUADV6na9pf915G6y/" +
                    "R2Pdf9P8i9bL1fj1MMt6f2L5UrjkC0JCRJIAK5XonZR26QhIBt2O7IhHiNnb6xzVsF1ryndVH9ShhdPPEbVkNAuyHkQR19T5CGZ1" +
                    "e52RfbR9jdKSQzSFvXAo6QGGBLU1fB0oYVc7oojHwr1ow/7HkowQWyEJZKMMhri5I2yKSMPU2amsK+GcSRH74/iXtuh6JJgtoB2v" +
                    "S49C13aiv5JI4FSRZgVZSk52cBgSLPWftW1vQxFjOI9ORoOVJqi/KLnxuum9vnZsttV0/Y9Pny9xRTxif3RxK5xJJ6nTwhbI4pZ9" +
                    "7Q7OSLBZqlZwgeQ7pWvWgjeniNNg7OZg6ZboBmSXQpNTkwnQSY5c0mpyxM7kxw7nR1wDz/uGA+BTe+3NwufNgsh6EtQBaGk1tUQu" +
                    "+2TL+rZEhG143DdEqjCcv7vq6Tmwcm5HsxUAXaBxCSStVF893s2OOE/3uiYs+2pnCIdFrB5U0XxEZZV8pkoNtHBZwcY0o7iS850E" +
                    "bvS+FvvwJJwq8+ouH4EtuAhAV6YxJFjiQO+uCFd378rIkewebpQRe+y6PDz6b7vR4teADiaALdSJvhdyIkF6nxl4G3321lrTOX4k" +
                    "ShqTZXqj5DAhVqssC2gpzIzPkrExtl1+TF7TI1o5GpurazPH/Igp5lYzICFSi0M01Y5Kp5ubI7s//lHExVBsiIQMLBprzsEd/V8X" +
                    "dhixrjHsyI54XDuurdnsAF8jFgx8VS3Ijp+o0YhL5ec/ijgC2ZPq49soodn5qRr4yO+AB3pf90Jp10MZ3ym4Ywu2Z2Mvf21c4+Hv" +
                    "9RP/KOIkOFWgeJAKRfQy4XSNI61pOHKPj+Z9jPVntSK8STkWgaQJsS6gklu1PoY434Ld7Jb43L/zdqQkxGavB9QjpTLbdffvofF1" +
                    "evGmsbci7RFIp+58hQTb+bcNttNsawTRJuLLtdch4Sf8FYrojmOKyPudHuv8eu/HWNavAlNZTVJI6DPuEyhtkRkrC3CJbWeJ0Vsg" +
                    "Ap33tSLlNIoerdY+ZpCcp7BntwTW29f4YomysHtZWNd3daQOcTm+V1vRaU0rP+IJuMb7ev4zj5r2e6zWiBekmT6eds8e+rQ8V2rr" +
                    "+sQ1oj+mfsnrLYo4q1mvgevQcFr1Xo12vxd3M8uO/SMUCbbeX14wceZBtgdFxK4wt3VbT8iIfcYbjsPxNpvXaGxWhb3g8xvyfkDp" +
                    "3Hb49ZSZlavb4hWkS1xD5UVGRo5Z73B+xKOgN67W9wh5A1iy3VSAuhWBG3Dk8Qey3bYAT7uUlBvusv62LOsROT0IXsPoqIy/fk3u" +
                    "FVLyjoppW0ufkgv4ObvfiZEnpJSFFrOTpCWEl+OQIrYoZNyNW2NrBNu0d39NKnF4RwBZK+ZABhp7JwEiG3hOM0PNw9rgGXu+27tH" +
                    "5KKzWTMAGShrdOiby0LuhTWdH48Yq7ljPjuCe8mi88quh5d1vLIL8xX5Bn7kHWwI8jabOurP63liRyIToBE8vZKXJEX2S40o4ohr" +
                    "drvzTnvhjz9Dg7PRlUvtmnXpxBgEbP+GhuDd1sKWVM3cyWWTV60v2RIEUpmgX6kIqFlMSXCXawKdjBizqUulSB9APFbiGEXVrZP6" +
                    "ssdpmQadYLvz5uUXfDlR32dI+b9SgWtFVnGxom2VS6S50/q7tJDhxl+D5Mf6uwV+YTwirwGDNGpTZmrW+TMfz0s55J3Yy+ZNCPaG" +
                    "NEvCduACsB5e5KmXxp7yvAkA+D/q9zZlvPDEtAAAAABJRU5ErkJggg=="
                },
                { 10,
                    "iVBORw0KGgoAAAANSUhEUgAAACYAAAAmCAMAAACf4xmcAAAAOVBMVEUAAAD///9NJQx5PBtsNxs2GQg1GQifk2FuZ1AzPE4qMUBD" +
                    "TWFDTWCVklIrOyNZU1EoOjw6TTAoOj140S+7AAAA4klEQVR42rXU2w7CIBBF0VqpZQ4owv9/rAPTcglYXnQnnZKwEhIeWH7dbZqw" +
                    "ddxj2zbF3WdMJTVhSlRmSo2RqMKkRmRV2F0NEtGwWCd61vVHts7ZGsvXO9gvLZl9TYBMIp3bOVkBWLiW7VViBww6k0sGTUS74TRn" +
                    "jLUkqmEE/mxUUdg0r5nl0p8GjDpmiMbMxJA6GFoGsqIADcQhpxrUDCCKRwGgIwDWiKoZl1GRi+tZn3MhVExfsFAzfFNcZk4PmX+H" +
                    "1Mm8A3r48v6AJ/PoHYT5OeOC9zUrDg17sjvZtF8/vB8v6hpTJX6sZQAAAABJRU5ErkJggg=="
                }
            };
            private static readonly Dictionary<int, Texture2D> cache =
                new Dictionary<int, Texture2D>();

            public static bool TryGet(int character, out Texture texture)
            {
                texture = null;
                Texture2D cached;
                if (cache.TryGetValue(character, out cached) && cached != null)
                {
                    texture = cached;
                    return true;
                }
                string encoded;
                if (!data.TryGetValue(character, out encoded)) return false;
                try
                {
                    Texture2D image = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    if (!image.LoadImage(Convert.FromBase64String(encoded), false))
                    {
                        UnityEngine.Object.Destroy(image);
                        return false;
                    }
                    image.filterMode = FilterMode.Point;
                    image.wrapMode = TextureWrapMode.Clamp;
                    image.name = "EtgmWikiPortrait_" + character;
                    cache[character] = image;
                    texture = image;
                    return true;
                }
                catch (Exception) { return false; }
            }
        }
    }
}
