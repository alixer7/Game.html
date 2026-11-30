// Golden-data generator for phase 2: scene graph, .object/.ase loaders, vertex colours (bone weights),
// Animation::Apply and the complete AnimCollection - all compiled from the ORIGINAL sources (engine
// mirror assembled by build.sh; only renderer/system plumbing is stubbed).
//
// Run with the data root (containing media/...) as working directory.
//
// Records (';' separated, floats %.9g):
//   node;<name>;<parent>;<localmode>;pos xyz;rot xyzw;derivedpos xyz;derivedrot xyzw
//   obj;<name>;<node>;pos xyz;rot xyzw;derivedpos xyz;derivedrot xyzw;aabbmin xyz;aabbmax xyz
//   mesh;<file>;<submesh>;<triangles>;<diffuse>;<normal>;<specular>;<illum>;<shininess>;<specamount>;<selfillum xyz>;<fnv>
//   tri;<file>;<submesh>;<triangle>;45 floats (pos, normal, uv, tangent, bitangent per vertex)
//   gaabb;<file>;min xyz;max xyz
//   vcolor;<count>;<fnv>
//   vc;<x>;<y>;<z>;<r>;<g>;<b>                 (sampled)
//   apply;<anim>;<frame>;<node>;derivedpos xyz;derivedrot xyzw
//   applyobj;<anim>;<frame>;<object>;derivedpos xyz
//   smooth;<frame>;<node>;pos xyz;rot xyzw
//   quadrant;<id>;<velocity>;<angle>;pos xyz
//   canim;<index>;<name>;<frameCount>;<type>;<currentFoot>
//   cvar;<index>;<name>;<value>
//   ctouch;<index>;<touch>;<frame>;xyz
//   ckey;<index>;<node>;<frame>;rot xyzw;pos xyz
//   crude;<query>;<ids...>
//   qid;<index>;<quadrant id>

#include "utils/animation.hpp"
#include "utils/animationextensions/footballanimationextension.hpp"
#include "utils/objectloader.hpp"
#include "scene/objects/geometry.hpp"
#include "scene/scene3d/scene3d.hpp"
#include "managers/resourcemanagerpool.hpp"
#include "onthepitch/player/humanoid/animcollection.hpp"

#include <cstdio>
#include <cstdint>
#include <set>

using namespace blunted;

static void F(float f) { printf(";%.9g", f); }
static void V(const Vector3 &v) { F(v.coords[0]); F(v.coords[1]); F(v.coords[2]); }
static void Q(const Quaternion &q) { F(q.elements[0]); F(q.elements[1]); F(q.elements[2]); F(q.elements[3]); }

static uint64_t fnv(uint64_t h, float f) {
  uint32_t bits; memcpy(&bits, &f, 4);
  for (int i = 0; i < 4; i++) { h ^= (bits >> (i * 8)) & 0xff; h *= 1099511628211ULL; }
  return h;
}

static void DumpNode(boost::intrusive_ptr<Node> node, const std::string &parent) {
  printf("node;%s;%s;%i", node->GetName().c_str(), parent.c_str(), (int)node->GetLocalMode());
  V(node->GetPosition()); Q(node->GetRotation()); V(node->GetDerivedPosition()); Q(node->GetDerivedRotation());
  printf("\n");
  std::vector < boost::intrusive_ptr<Node> > children;
  node->GetNodes(children, false);
  for (unsigned int i = 0; i < children.size(); i++) DumpNode(children[i], node->GetName());
}

static void DumpMesh(const std::string &file) {
  boost::intrusive_ptr < Resource<GeometryData> > geometry = ResourceManagerPool::GetInstance().GetManager<GeometryData>(e_ResourceType_GeometryData)->Fetch(file, true);
  std::vector<MaterializedTriangleMesh> &meshes = geometry->GetResource()->GetTriangleMeshesRef();
  for (unsigned int m = 0; m < meshes.size(); m++) {
    MaterializedTriangleMesh &mesh = meshes[m];
    int triangles = mesh.verticesDataSize / 5 / 9;
    uint64_t h = 1469598103934665603ULL;
    for (int i = 0; i < mesh.verticesDataSize; i++) h = fnv(h, mesh.vertices[i]);
    Material &mat = mesh.material;
    printf("mesh;%s;%u;%i;%s;%s;%s;%s", file.c_str(), m, triangles,
           mat.diffuseTexture ? mat.diffuseTexture->GetIdentString().c_str() : "",
           mat.normalTexture ? mat.normalTexture->GetIdentString().c_str() : "",
           mat.specularTexture ? mat.specularTexture->GetIdentString().c_str() : "",
           mat.illuminationTexture ? mat.illuminationTexture->GetIdentString().c_str() : "");
    if (mat.diffuseTexture) { F(mat.shininess); F(mat.specular_amount); V(mat.self_illumination); } else { printf(";0;0;0;0;0"); }
    printf(";%016llx\n", (unsigned long long)h);
    std::set<int> sample;
    sample.insert(0); sample.insert(1); sample.insert(triangles / 3); sample.insert(triangles / 2); sample.insert(triangles - 1);
    for (std::set<int>::iterator t = sample.begin(); t != sample.end(); t++) {
      if (*t < 0 || *t >= triangles) continue;
      printf("tri;%s;%u;%i", file.c_str(), m, *t);
      for (int e = 0; e < 5; e++) for (int v = 0; v < 9; v++) F(mesh.vertices[e * triangles * 9 + *t * 9 + v]);
      printf("\n");
    }
  }
  AABB aabb = geometry->GetResource()->GetAABB();
  printf("gaabb;%s", file.c_str()); V(aabb.minxyz); V(aabb.maxxyz); printf("\n");
}

static void DumpApply(Animation *anim, const std::string &name, int frame, std::map < const std::string, boost::intrusive_ptr<Node> > &nodeMap, std::list < boost::intrusive_ptr<Geometry> > &bodyParts) {
  anim->Apply(nodeMap, frame, 0, false);
  for (std::map < const std::string, boost::intrusive_ptr<Node> >::iterator it = nodeMap.begin(); it != nodeMap.end(); it++) {
    printf("apply;%s;%i;%s", name.c_str(), frame, it->first.c_str()); V(it->second->GetDerivedPosition()); Q(it->second->GetDerivedRotation()); printf("\n");
  }
  for (std::list < boost::intrusive_ptr<Geometry> >::iterator it = bodyParts.begin(); it != bodyParts.end(); it++) {
    printf("applyobj;%s;%i;%s", name.c_str(), frame, (*it)->GetName().c_str()); V((*it)->GetDerivedPosition()); printf("\n");
  }
}

int main(int argc, char **argv) {
  boost::shared_ptr<Scene3D> scene3D(new Scene3D());
  ObjectLoader loader;

  // ---- A: player.object node tree (as AnimCollection::Load prepares it)
  boost::intrusive_ptr<Node> playerNode = loader.LoadObject(scene3D, "media/objects/players/player.object");
  playerNode->SetName("player");
  playerNode->SetLocalMode(e_LocalMode_Absolute);
  DumpNode(playerNode, "");
  std::list < boost::intrusive_ptr<Geometry> > bodyParts;
  playerNode->GetObjects<Geometry>(e_ObjectType_Geometry, bodyParts, true);
  for (std::list < boost::intrusive_ptr<Geometry> >::iterator it = bodyParts.begin(); it != bodyParts.end(); it++) {
    boost::intrusive_ptr<Geometry> g = *it;
    printf("obj;%s;%s", g->GetName().c_str(), g->GetParent() ? g->GetParent()->GetName().c_str() : "");
    V(g->GetPosition()); Q(g->GetRotation()); V(g->GetDerivedPosition()); Q(g->GetDerivedRotation());
    AABB a = g->GetAABB(); V(a.minxyz); V(a.maxxyz);
    printf("\n");
  }
  { AABB a = playerNode->GetAABB(); printf("nodeaabb;player"); V(a.minxyz); V(a.maxxyz); printf("\n"); }

  // ---- B: meshes
  const char *meshes[] = {
    "media/objects/players/models/pelvis.ase", "media/objects/players/models/trunk.ase", "media/objects/players/models/head.ase",
    "media/objects/players/models/upperarm.ase", "media/objects/players/models/lowerarm.ase", "media/objects/players/models/upperleg.ase",
    "media/objects/players/models/lowerleg.ase", "media/objects/players/models/foot.ase", "media/objects/players/models/fullbody.ase",
    "media/objects/players/hairstyles/short01.ase", "media/objects/players/hairstyles/long01.ase", "media/objects/balls/generic.ase" };
  for (unsigned int i = 0; i < sizeof(meshes) / sizeof(meshes[0]); i++) DumpMesh(meshes[i]);

  // ---- C: vertex colours (bone weights of the fullbody mesh)
  {
    std::map<Vector3, Vector3> colorCoords;
    GetVertexColors(colorCoords);
    uint64_t h = 1469598103934665603ULL;
    int n = 0;
    for (std::map<Vector3, Vector3>::iterator it = colorCoords.begin(); it != colorCoords.end(); it++, n++) {
      for (int c = 0; c < 3; c++) { h = fnv(h, it->first.coords[c]); }
      for (int c = 0; c < 3; c++) { h = fnv(h, it->second.coords[c]); }
      if (n % 97 == 0) { printf("vc"); V(it->first); V(it->second); printf("\n"); }
    }
    printf("vcolor;%u;%016llx\n", (unsigned int)colorCoords.size(), (unsigned long long)h);
  }

  // ---- D: Animation::Apply on the player skeleton
  std::map < const std::string, boost::intrusive_ptr<Node> > nodeMap;
  FillNodeMap(playerNode, nodeMap);
  const char *applyAnims[] = { "media/animations/base.anim.util", "media/animations/straight.anim.util",
    "media/animations/shot/walk/090_2step.anim", "media/animations/pass/idle/000.anim", "media/animations/movement/sprint/000_idlelevel1.anim",
    "media/animations/ballcontrol/idle/045.anim", "media/animations/trap/walk/000.anim", "media/animations/sliding/sprint/000.anim" };
  for (unsigned int a = 0; a < sizeof(applyAnims) / sizeof(applyAnims[0]); a++) {
    std::ifstream exists(applyAnims[a]);
    if (!exists.good()) { printf("missing;%s\n", applyAnims[a]); continue; }
    for (int mirror = 0; mirror < 2; mirror++) {
      Animation *anim = new Animation();
      boost::shared_ptr<FootballAnimationExtension> extension(new FootballAnimationExtension(anim));
      anim->AddExtension("football", extension);
      anim->Load(applyAnims[a]);
      if (mirror) anim->Mirror();
      std::string name = std::string(applyAnims[a]) + (mirror ? "|m" : "");
      Vector3 tp; int tf = -1;
      extension->GetFirstTouch(tp, tf);
      std::set<int> frames;
      frames.insert(0); frames.insert(anim->GetFrameCount() / 2); frames.insert(anim->GetFrameCount() - 1);
      if (tf >= 0) frames.insert(tf);
      for (std::set<int>::iterator f = frames.begin(); f != frames.end(); f++) DumpApply(anim, name, *f, nodeMap, bodyParts);
      delete anim;
    }
  }

  // smoothed Apply sequence (the in-game path: smoothing, base position/rotation, offsets, movement history)
  {
    Animation *anim = new Animation();
    boost::shared_ptr<FootballAnimationExtension> extension(new FootballAnimationExtension(anim));
    anim->AddExtension("football", extension);
    anim->Load("media/animations/shot/walk/090_2step.anim");
    MovementHistory history;
    std::map < std::string, BiasedOffset > offsets;
    BiasedOffset off; off.bias = 0.35f; off.orientation.SetAngleAxis(0.4f, Vector3(0, 0, 1)); off.isRelative = true;
    offsets.insert(std::make_pair(std::string("neck"), off));
    BiasedOffset off2; off2.bias = 0.2f; off2.orientation.SetAngleAxis(-0.3f, Vector3(1, 0, 0)); off2.isRelative = false;
    offsets.insert(std::make_pair(std::string("middle"), off2));
    for (int frame = 0; frame < anim->GetFrameCount() + 3; frame++) {
      anim->Apply(nodeMap, frame, (frame * 3) % 11, true, 0.6f, Vector3(3.0f, -2.0f, 0.0f), 0.7f, offsets, &history, 10, false, true);
      for (std::map < const std::string, boost::intrusive_ptr<Node> >::iterator it = nodeMap.begin(); it != nodeMap.end(); it++) {
        printf("smooth;%i;%s", frame, it->first.c_str()); V(it->second->GetPosition()); Q(it->second->GetRotation()); printf("\n");
      }
    }
    delete anim;
  }

  // ---- E: the complete animation collection
  AnimCollection collection(scene3D);
  collection.Load("media/animations");
  for (int q = 0; q < 34; q++) {
    const Quadrant &quadrant = collection.GetQuadrant(q);
    printf("quadrant;%i;%i", quadrant.id, (int)quadrant.velocity); F(quadrant.angle); V(quadrant.position); printf("\n");
  }
  const std::vector<Animation*> &anims = collection.GetAnimations();
  const char *vars[] = { "type", "touch_bodypart", "touchframe", "quadrant_id", "animdifficultyfactor", "priority", "balldirection",
                         "incomingballdirection", "bumpdirection", "outgoing_special_state", "incoming_special_state",
                         "outgoing_retain_state", "incoming_retain_state", "lastditch", "triptype", "specialvar1", "specialvar2",
                         "forcedfoot", "touchfoot", "baseanim", "idlelevel", "steps" };
  for (unsigned int i = 0; i < anims.size(); i++) {
    Animation *anim = anims[i];
    printf("canim;%u;%s;%i;%s;%i\n", i, anim->GetName().c_str(), anim->GetFrameCount(), anim->GetAnimType().c_str(), (int)anim->GetCurrentFoot());
    for (unsigned int v = 0; v < sizeof(vars) / sizeof(vars[0]); v++) {
      const std::string &value = anim->GetVariable(vars[v]);
      if (value != "") printf("cvar;%u;%s;%s\n", i, vars[v], value.c_str());
    }
    boost::shared_ptr<FootballAnimationExtension> ext = boost::static_pointer_cast<FootballAnimationExtension>(anim->GetExtension("football"));
    for (int t = 0; t < ext->GetTouchCount(); t++) {
      Vector3 pos; int frame; ext->GetTouch(t, pos, frame);
      printf("ctouch;%u;%i;%i", i, t, frame); V(pos); printf("\n");
    }
    if (anim->GetName().compare(0, 7, "autogen") == 0 && i % 5 == 0) {
      std::vector<NodeAnimation*> &nodes = anim->GetNodeAnimations();
      int fs[] = { 0, 1, 6, 12, 18, 23, 24, 30 };
      for (unsigned int n = 0; n < nodes.size(); n++) {
        for (unsigned int k = 0; k < sizeof(fs) / sizeof(int); k++) {
          Quaternion q; Vector3 p;
          anim->GetKeyFrame(nodes[n]->nodeName, fs[k], q, p);
          printf("ckey;%u;%s;%i", i, nodes[n]->nodeName.c_str(), fs[k]); Q(q); V(p); printf("\n");
        }
      }
    }
  }

  // ---- crude selection queries
  e_FunctionType types[] = { e_FunctionType_Movement, e_FunctionType_BallControl, e_FunctionType_Trap, e_FunctionType_ShortPass,
                             e_FunctionType_LongPass, e_FunctionType_HighPass, e_FunctionType_Shot, e_FunctionType_Deflect,
                             e_FunctionType_Interfere, e_FunctionType_Trip, e_FunctionType_Sliding, e_FunctionType_Special };
  e_Velocity velos[] = { e_Velocity_Idle, e_Velocity_Dribble, e_Velocity_Walk, e_Velocity_Sprint };
  int queryID = 0;
  for (unsigned int t = 0; t < sizeof(types) / sizeof(types[0]); t++) {
    for (unsigned int v = 0; v < 4; v++) {
      for (int variant = 0; variant < 4; variant++) {
        CrudeSelectionQuery query;
        query.byFunctionType = true;
        query.functionType = types[t];
        query.byIncomingVelocity = true;
        query.incomingVelocity = velos[v];
        query.incomingVelocity_Strict = (variant & 1) != 0;
        query.incomingVelocity_ForceLinearity = (variant & 2) != 0;
        query.incomingVelocity_NoDribbleToIdle = variant == 2;
        query.byIncomingBodyDirection = true;
        query.incomingBodyDirection = Vector3(0, -1, 0).GetRotated2D(variant * 0.4f - 0.6f);
        query.incomingBodyDirection_Strict = variant == 1;
        query.incomingBodyDirection_ForceLinearity = variant == 3;
        query.byOutgoingVelocity = variant == 2;
        query.outgoingVelocity = velos[(v + 1) % 4];
        query.bySide = variant == 3;
        query.lookAtVecRel = Vector3(0.3f, -1, 0).GetNormalized();
        query.byPickupBall = variant == 1;
        query.pickupBall = (t % 2) == 0;
        query.allowLastDitchAnims = variant == 0;
        query.byIncomingBallDirection = (types[t] == e_FunctionType_Trap || types[t] == e_FunctionType_Deflect) && variant != 1;
        query.incomingBallDirection = Vector3(0.2f, 1, -0.3f * variant).GetNormalized();
        query.byOutgoingBallDirection = (types[t] == e_FunctionType_ShortPass || types[t] == e_FunctionType_Shot) && variant >= 2;
        query.outgoingBallDirection = Vector3(-0.5f, -1, 0.1f).GetNormalized();
        query.byTripType = types[t] == e_FunctionType_Trip;
        query.tripType = 1 + variant % 3;
        query.heedForcedFoot = variant == 2;
        query.strongFoot = (v % 2) ? e_Foot_Left : e_Foot_Right;
        if (variant == 3) query.properties.Set("incoming_retain_state", "retain");
        DataSet dataSet;
        collection.CrudeSelection(dataSet, query);
        printf("crude;%i", queryID++);
        for (DataSet::iterator it = dataSet.begin(); it != dataSet.end(); it++) printf(";%i", *it);
        printf("\n");
      }
    }
  }

  for (unsigned int i = 0; i < anims.size(); i += 7) {
    printf("qid;%u;%i\n", i, collection.GetQuadrantID(anims[i], anims[i]->GetOutgoingMovement() * 0.9f, anims[i]->GetOutgoingAngle()));
  }

  return 0;
}
