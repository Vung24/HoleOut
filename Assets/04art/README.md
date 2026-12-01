# Art

Tổ chức tài nguyên theo nơi sử dụng. Giữ phong cách gameplay thống nhất khi bổ sung art cho các màn hình.

- `Branding/AppIcon`: biểu tượng ứng dụng.
- `Gameplay/BoardArtKit`: sprite ghép bàn chơi.
- `Gameplay/BoardBlock`: mesh, material và shader riêng của khối.
- `Gameplay/Materials`: material và font asset dành cho gameplay.
- `UI/Home`, `UI/Gameplay`, `UI/BoosterBar`, `UI/PauseDialog`, `UI/Tutorial`, `UI/Mascot`: art theo thành phần giao diện.
- `Shared`: font, material, mesh, shader, sprite, texture, VFX và media dùng chung hoặc chưa xác định được một tính năng sở hữu riêng.
- `Development/CharacterCandidates`: tài nguyên nhân vật ứng viên, scene xem thử và công cụ đi kèm.

Đặt art mới trong nhóm tính năng tương ứng; chỉ đưa vào `Shared` khi dùng chung. Prefab gameplay và UI tiếp tục nằm trong `Assets/03prefab`; animation trong `Assets/05animation`.

Khi chuyển asset, giữ nguyên file `.meta` đi kèm và cập nhật đường dẫn trong công cụ hoặc test. Không chuyển tài nguyên trong `Resources` vào đây khi chưa kiểm tra cách tải lúc chạy.
