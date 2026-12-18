// Snowman Imprection - Broodpincer jumpscare
// The same black-background jumpscare as the Slushcrawler's (see SlushcrawlerJumpscare for how it works),
// set up for the spider: when a Broodpincer kills you, everything goes pure black and it lunges out of the
// dark playing its "Jumpscare" clip (fangs spread, pincers snapping beside its face, front legs raised).
// It is a much bigger monster, so it starts further away, stops further back and is lit from below.
// It is shown at its real size (it used to come out 1.8x too big, so its head lunged past your eyes and you
// saw legs or nothing), and its eyes are kept in front of you for the whole clip.
//
// Put it on the Broodpincer next to its DamageDealer (Build Game Scene does this).

using UnityEngine;

namespace SnowmanImprection.Monsters
{
    public class BroodpincerJumpscare : SlushcrawlerJumpscare
    {
        // Starting values for a newly added component; everything stays editable in the Inspector.
        public BroodpincerJumpscare()
        {
            faceDistance = 2.2f;
            realSize = true;
            followFace = true;
            startDistance = 12f;
            shake = 0.03f;
            faceLight = new Color(1f, 0.89f, 0.81f);
            faceLightIntensity = 4f;
            faceLightRange = 9f;
            faceLightOffset = new Vector3(0f, -0.7f, 0.25f);
        }
    }
}
