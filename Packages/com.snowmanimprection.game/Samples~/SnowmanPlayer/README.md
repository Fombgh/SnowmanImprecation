# Snowman Player

`SnowmanPlayer.fbx`: the snowman (about 1 m tall at size 1 (PlayerSize makes it 1.8x in game)) with red mitten hands, a striped scarf and stick arms, one armature.

Bones the scripts use (found by name): `Body`, `Head` (+ `EyeCenter`, `NoseTip` helpers),
`Hand_L/R` (origin = controller grip point), `Fingers_L/R` and `Thumb_L/R` (the parts that curl),
`Fingers_*_Closed` / `Thumb_*_Closed` (closed-pose helpers), `Wrist_L/R`, `Arm_L/R` (stretchy sticks).

Textures (256 px, tiling) are in `Textures/`; Unity finds them by name. `*_Normal` ones are set to Normal Map automatically.

Import: Rig = Generic (the default). Leave "Optimize Game Objects" off.

Set up with **Tools > Snowman Imprection > Add Snowman To Selected Player** (select the object with ArmLocomotion)
and **Tools > Snowman Imprection > Create Remote Snowman Prefab** (for multiplayer).
Source .blend and the build script are in `SourceArt/SnowmanPlayer` in the repository.
