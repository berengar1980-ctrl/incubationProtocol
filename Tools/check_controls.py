"""Asset-free regression checks for control math and source wiring (not a Unity runtime test)."""
from pathlib import Path
import math
import re
import unittest

R = Path(__file__).resolve().parents[1] / "Assets/Survival/Runtime"
p = (R / "PlayerSurvival.cs").read_text()
c = (R / "PlayerCombat.cs").read_text()
b = (R / "BakedMotion.cs").read_text()
cam = (R / "TacticalCamera.cs").read_text()
ctrl = (R / "ControlInput.cs").read_text()

def clamp(v, lo, hi):
    return min(hi, max(lo, v))

def delta(a,b):
    return (b-a+180)%360-180

class Controls(unittest.TestCase):
    def test_zoom_18_notches_both_ways(self):
        for start, direction, expected in [(210,1,3),(3,-1,210)]:
            distance = start
            for _ in range(18):
                distance=clamp(distance*math.exp(-direction*math.log(210/3)/18),3,210)
            self.assertAlmostEqual(distance,expected)
        self.assertIn('Mathf.Log(maxDistance/minDistance)/18f',cam)
        self.assertIn('KeepPlatformSpecificInputRange',ctrl)
        self.assertIn('delta/=120f',ctrl)
        self.assertIn('return delta;',ctrl)

    def test_speed_constants_and_server_displacement(self):
        self.assertIn('WalkSpeed=2.2f, RunSpeed=5f, CrouchSpeed=1.4f, AimWalkSpeed=1.6f',p)
        self.assertIn('crouch?CrouchSpeed:aim?AimWalkSpeed:run?RunSpeed:WalkSpeed',p)
        self.assertIn('Vector3.ClampMagnitude(actual/dt,RunSpeed)',p)
        for speed,reference in [(2.2,1.65),(5,3),(1.4,1.2),(1.6,1.65)]:
            self.assertAlmostEqual(reference*clamp(speed/reference,.15,3),speed)
        self.assertIn('speed/reference',b)

    def test_aim_limits_and_projection(self):
        for body in range(0,360,15):
            for heading in range(0,360,15):
                yaw=body+clamp(delta(body,heading),-60,60)
                self.assertLessEqual(abs(delta(body,yaw)),60)
        # Camera ray pointing down intersects the chosen weapon-height plane.
        origin=(3,20,7); ray=(.2,-.8,.4)
        for height in (.85,1.35):
            t=(height-origin[1])/ray[1]
            point=tuple(o+t*d for o,d in zip(origin,ray))
            self.assertAlmostEqual(point[1],height)
            yaw=math.atan2(point[0],point[2]); r=math.hypot(point[0],point[2])
            self.assertAlmostEqual(math.sin(yaw)*r,point[0])
            self.assertAlmostEqual(math.cos(yaw)*r,point[2])
        self.assertIn('AimHeight(crouched)',cam)
        self.assertIn('MaxAimTwist=60f, MaxAimPitch=25f',p)
        self.assertIn('Quaternion.RotateTowards(Quaternion.identity,correction*total,75)',b)

    def test_ik_elbow_reach(self):
        # The law-of-cosines solution keeps both segment lengths for reachable and clamped goals.
        for l1,l2 in [(.29,.25),(.35,.15)]:
            reach=lambda flex:math.sqrt(l1*l1+l2*l2+2*l1*l2*math.cos(math.radians(flex)))
            for goal in (.01,.2,.4,.7):
                d=clamp(goal,reach(155),reach(5))
                x=(l1*l1+d*d-l2*l2)/(2*d)
                y=math.sqrt(max(0,l1*l1-x*x))
                self.assertAlmostEqual(math.hypot(x,y),l1)
                self.assertAlmostEqual(math.hypot(d-x,y),l2)
                self.assertGreaterEqual(d,abs(l1-l2))
                self.assertLessEqual(d,l1+l2)
        self.assertIn('d=Mathf.Clamp(d,Reach(155),Reach(5))',b)
        self.assertIn('SolveArm("r"',b)
        self.assertIn('SolveArm("l"',b)

    def test_server_shot_and_grip_wiring(self):
        self.assertIn('DefaultExecutionOrder(90)',b)
        self.assertIn('DefaultExecutionOrder(100)',c)
        self.assertIn('new Ray(weapon.muzzle.position,weapon.muzzle.forward)',b)
        self.assertIn('motion.TryGetShotRay(out var ray)',c)
        self.assertIn('FirstExternalHit(start,direction,70',c)
        self.assertNotIn('start=visual.muzzle.position',c)
        self.assertIn('if(!IsSpawned||!IsServer||pendingShot<0)',c)
        self.assertIn('unchecked((int)(sequence-serverAimSequence))<0',p)
        self.assertIn('AimRange.Value=Mathf.Clamp',p)
        self.assertIn('mountFromPalm',b)
        self.assertIn('mountFromHand',b)
        self.assertIn('new(-.01f,-.005f,.005f)',b)
        self.assertIn('new(-.01f,.015f,.03f)',b)

if __name__ == '__main__':
    unittest.main(verbosity=2)
