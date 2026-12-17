# Lobby Computer

`LobbyComputer.fbx`: a wooden computer for the lobby desk, sized for the 1.8x snowman (keys 0.195 m, 0.23 m apart).
Build Game Scene puts it on the map's computer desk and adds `SnowmanOS`, which runs the screen and keys.

- Origin: on the desk top, at the front edge of the keyboard. The map desk top is 1.25 m above the lobby floor.
- `Key_A` ... `Key_Z`, `Key_0` ... `Key_9`, `Key_Backspace`, `Key_Up`, `Key_Down`, `Key_Option1/2/3`, `Key_Enter`:
  one object per key, pivot at the bottom of the cap, so it can sink when pressed.
- `Screen`: the monitor's screen quad (UV 0-1). Snowman OS draws on top of it.
- `Keyboard_Case`, `Monitor`, `Speakers`: wood (`T_Wood`), climbable.
- Textures: `T_LobbyComputerAtlas` (key labels, pixel style, Point filter), `T_Wood`, `T_FrameIcon`.
- `Fonts/DejaVuSansMono-Bold.ttf`: the screen font (Bitstream Vera license, see `DejaVu-LICENSE.txt`).

Source: `SourceArt/LobbyComputer/build_lobby_computer.py` (Blender 5.0 / bpy) in the repository.

## Shop box and pickaxe
- `ShopBox.fbx`: the industrial shop box (1.6 x 1.5 x 2.2 m, origin on the floor). `ShopBox_Door` (lower) and `ShopBox_Door2` (upper) are the shutter panels that slide up inside the front wall (origins at their bottom edge), `ShopBox_ItemSpawn` is where the item appears, `ShopBox_Lamp` is the warning beacon, `ShopBox_ReadyLight` the green light. Script: `ShopBox`.
- `Pickaxe.fbx`: 1.0 m handle, 0.94 m head, origin = where the mitten holds it (`Pickaxe_Grip`). Script: `Grabbable`.
- Source: `SourceArt/LobbyComputer/build_shop_box.py`.
