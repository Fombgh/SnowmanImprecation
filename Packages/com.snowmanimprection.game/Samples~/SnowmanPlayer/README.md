# Snowman Player

`SnowmanPlayer.fbx`: the snowman (about 0.96 m tall) with red mitten hands and stick arms, one armature.

Bones the scripts use (found by name): `Body`, `Head` (+ `EyeCenter`, `NoseTip` helpers),
`Hand_L/R` (origin = controller grip point), `Fingers_L/R` and `Thumb_L/R` (the parts that curl),
`Fingers_*_Closed` / `Thumb_*_Closed` (closed-pose helpers), `Wrist_L/R`, `Arm_L/R` (stretchy sticks).

Import: Rig = Generic (the default). Leave "Optimize Game Objects" off.

Set up with **Tools > Snowman Imprection > Add Snowman To Selected Player** (select the object with ArmLocomotion)
and **Tools > Snowman Imprection > Create Remote Snowman Prefab** (for multiplayer).
Source .blend and the build script are in `SourceArt/SnowmanPlayer` in the repository.
