// Golden-data generator for the .anim loader port.
//
// Compiles the ORIGINAL blunted2 utils/animation.cpp (only Animation::Apply is cut out by build.sh,
// because it needs the scene graph), footballanimationextension.cpp and xmlloader.cpp, and dumps
// everything that animation selection reads, for every animation file, plain and mirrored - exactly
// the way AnimCollection::Load loads them (football extension attached BEFORE Load, Mirror() after).
//
// usage: anim_ref <data root> <relative anim path>...
//
// Output records:
//   anim;<path>;<mirror>;<name>;<frameCount>;<effective>;<type>;<currentFoot>;<outgoingFoot>
//   derived;<path>;<mirror>;<translation xyz>;<incomingMovement xyz>;<incomingVelocity>;<outgoingMovement xyz>;
//           <outgoingVelocity>;<rangedOutgoingMovement xyz>;<outgoingDirection xyz>;<outgoingAngle>;
//           <incomingBodyAngle>;<outgoingBodyAngle>;<incomingBodyDirection xyz>;<outgoingBodyDirection xyz>
//   var;<path>;<mirror>;<name>;<value>
//   touch;<path>;<mirror>;<index>;<frame>;<x>;<y>;<z>
//   key;<path>;<mirror>;<node>;<frame>;<exact>;<qx>;<qy>;<qz>;<qw>;<px>;<py>;<pz>

#include "animation.hpp"
#include "animationextensions/footballanimationextension.hpp"

#include <cstdio>
#include <set>
#include <string>

using namespace blunted;

static void V(const Vector3 &v) { printf(";%.9g;%.9g;%.9g", v.coords[0], v.coords[1], v.coords[2]); }
static void F(float f) { printf(";%.9g", f); }

int main(int argc, char **argv) {
  std::string root = argv[1];
  for (int a = 2; a < argc; a++) {
    std::string rel = argv[a];
    for (int mirror = 0; mirror < 2; mirror++) {
      Animation *animation = new Animation();
      boost::shared_ptr<FootballAnimationExtension> extension(new FootballAnimationExtension(animation));
      animation->AddExtension("football", extension);
      animation->Load(root + "/" + rel);
      if (mirror == 1) animation->Mirror();

      std::string name = animation->GetName().substr(root.size() + 1);
      printf("anim;%s;%i;%s;%i;%i;%s;%i;%i\n", rel.c_str(), mirror, name.c_str(), animation->GetFrameCount(),
             animation->GetEffectiveFrameCount(), animation->GetAnimType().c_str(), (int)animation->GetCurrentFoot(),
             (int)animation->GetOutgoingFoot());

      printf("derived;%s;%i", rel.c_str(), mirror);
      V(animation->GetTranslation());
      V(animation->GetIncomingMovement());
      F(animation->GetIncomingVelocity());
      V(animation->GetOutgoingMovement());
      F(animation->GetOutgoingVelocity());
      V(animation->GetRangedOutgoingMovement());
      V(animation->GetOutgoingDirection());
      F(animation->GetOutgoingAngle());
      F(animation->GetIncomingBodyAngle());
      F(animation->GetOutgoingBodyAngle());
      V(animation->GetIncomingBodyDirection());
      V(animation->GetOutgoingBodyDirection());
      printf("\n");

      // variables: GetVariable for every tag present in the xml plus the ones Mirror/Convert may add
      std::set<std::string> varNames;
      boost::shared_ptr<XMLTree> custom = animation->GetCustomData();
      for (std::multimap<std::string, XMLTree>::iterator it = custom->children.begin(); it != custom->children.end(); it++) varNames.insert(it->first);
      varNames.insert("balldirection"); varNames.insert("incomingballdirection"); varNames.insert("bumpdirection");
      for (std::set<std::string>::iterator it = varNames.begin(); it != varNames.end(); it++) {
        printf("var;%s;%i;%s;%s\n", rel.c_str(), mirror, it->c_str(), animation->GetVariable(it->c_str()).c_str());
      }

      for (int t = 0; t < extension->GetTouchCount(); t++) {
        Vector3 pos; int frame;
        extension->GetTouch(t, pos, frame);
        printf("touch;%s;%i;%i;%i", rel.c_str(), mirror, t, frame);
        V(pos);
        printf("\n");
      }

      int fc = animation->GetFrameCount();
      std::set<int> frames;
      int fixed[] = { -1, 0, 1, 2, 3, 5, 8, 13, 21, 34, 55 };
      for (unsigned int i = 0; i < sizeof(fixed) / sizeof(int); i++) if (fixed[i] < fc + 6) frames.insert(fixed[i]);
      frames.insert(fc / 2); frames.insert(fc - 2); frames.insert(fc - 1); frames.insert(fc); frames.insert(fc + 1); frames.insert(fc + 5);
      std::vector<NodeAnimation*> &nodes = animation->GetNodeAnimations();
      for (unsigned int n = 0; n < nodes.size(); n++) {
        for (std::set<int>::iterator f = frames.begin(); f != frames.end(); f++) {
          Quaternion q; Vector3 p;
          bool exact = animation->GetKeyFrame(nodes[n]->nodeName, *f, q, p);
          printf("key;%s;%i;%s;%i;%i;%.9g;%.9g;%.9g;%.9g", rel.c_str(), mirror, nodes[n]->nodeName.c_str(), *f, exact ? 1 : 0,
                 q.elements[0], q.elements[1], q.elements[2], q.elements[3]);
          V(p);
          printf("\n");
        }
      }
      delete animation;
    }
  }
  return 0;
}
