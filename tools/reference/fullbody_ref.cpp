// Golden-data generator for the skinned fullbody model: HumanoidBase::PrepareFullbodyModel() and
// HumanoidBase::UpdateFullbodyModel() are extracted VERBATIM from the original humanoidbase.cpp (build.sh)
// into a minimal HumanoidBase that only has the members those two functions use. The humanoid and fullbody
// nodes are created exactly like in HumanoidBase::HumanoidBase (copies of the team/match templates).
//
// Records:
//   joint;<z>;<index>;<name>;origPos xyz;position xyz;orientation xyzw
//   sub;<z>;<subgeom>;<uniqueVertices>;<indices>;<fnv unique mesh>;<fnv weights>;<fnv indices>;<fnv final mesh>
//   wv;<z>;<subgeom>;<vertexID>;<bones>;(jointID;weight)...        (sampled)
//   uv;<z>;<subgeom>;<vertexID>;15 floats (pos, normal, uv, tangent, bitangent)   (sampled)

#include "utils/animation.hpp"
#include "utils/objectloader.hpp"
#include "scene/objects/geometry.hpp"
#include "scene/scene3d/scene3d.hpp"
#include "base/geometry/trianglemeshutils.hpp"
#include "onthepitch/player/humanoid/animcollection.hpp"
#include "main.hpp"

#include <cstdio>
#include <cstdint>

using namespace blunted;

typedef std::map < const std::string, boost::intrusive_ptr<Node> > NodeMap;

#include "humanoidbase_structs.inc"

class HumanoidBase {
  public:
    void PrepareFullbodyModel(std::map<Vector3, Vector3> &colorCoords);
    void UpdateFullbodyModel(bool updateSrc = false);

    boost::intrusive_ptr<Node> fullbodyNode;
    std::vector<FloatArray> uniqueFullbodyMesh;
    std::vector < std::vector<WeightedVertex> > weightedVerticesVec;
    unsigned int fullbodySubgeomCount;
    std::vector<int*> uniqueIndicesVec;
    std::vector<Joint> joints;
    boost::intrusive_ptr<Node> humanoidNode;
    NodeMap nodeMap;
    AnimApplyBuffer animApplyBuffer;
    float zMultiplier;
};

#include "humanoidbase_fullbody.inc"

static uint64_t fnvf(uint64_t h, float f) { uint32_t b; memcpy(&b, &f, 4); for (int i = 0; i < 4; i++) { h ^= (b >> (i * 8)) & 0xff; h *= 1099511628211ULL; } return h; }
static uint64_t fnvi(uint64_t h, int v) { uint32_t b = (uint32_t)v; for (int i = 0; i < 4; i++) { h ^= (b >> (i * 8)) & 0xff; h *= 1099511628211ULL; } return h; }
static void F(float f) { printf(";%.9g", f); }
static void V(const Vector3 &v) { F(v.coords[0]); F(v.coords[1]); F(v.coords[2]); }
static void Q(const Quaternion &q) { F(q.elements[0]); F(q.elements[1]); F(q.elements[2]); F(q.elements[3]); }

int main() {
  boost::shared_ptr<Scene3D> scene3D(new Scene3D());
  ObjectLoader loader;

  // Team::InitPlayers / Match::Match templates
  boost::intrusive_ptr<Node> playerNode = loader.LoadObject(scene3D, "media/objects/players/player.object");
  playerNode->SetName("player");
  playerNode->SetLocalMode(e_LocalMode_Absolute);
  boost::intrusive_ptr<Node> fullbodySource = loader.LoadObject(scene3D, "media/objects/players/fullbody.object");
  std::map<Vector3, Vector3> colorCoords;
  GetVertexColors(colorCoords);

  float heights[] = { 1.92f, 1.80f };
  for (int hi = 0; hi < 2; hi++) {
    HumanoidBase h;
    h.zMultiplier = (1.0f / defaultPlayerHeight) * heights[hi];
    boost::intrusive_ptr<Node> bla(new Node(*playerNode.get(), "", scene3D));
    h.humanoidNode = bla;
    h.humanoidNode->SetLocalMode(e_LocalMode_Absolute);
    boost::intrusive_ptr<Node> bla2(new Node(*fullbodySource.get(), int_to_str(hi + 1), scene3D));
    h.fullbodyNode = bla2;
    h.fullbodyNode->SetLocalMode(e_LocalMode_Absolute);
    FillNodeMap(h.humanoidNode, h.nodeMap);
    h.PrepareFullbodyModel(colorCoords);

    for (unsigned int j = 0; j < h.joints.size(); j++) {
      printf("joint;%i;%u;%s", hi, j, h.joints[j].node->GetName().c_str());
      V(h.joints[j].origPos); V(h.joints[j].position); Q(h.joints[j].orientation);
      printf("\n");
    }

    std::vector<MaterializedTriangleMesh> &meshes = boost::static_pointer_cast<Geometry>(h.fullbodyNode->GetObject("fullbody"))->GetGeometryData()->GetResource()->GetTriangleMeshesRef();
    for (unsigned int s = 0; s < h.fullbodySubgeomCount; s++) {
      const FloatArray &u = h.uniqueFullbodyMesh[s];
      uint64_t hu = 1469598103934665603ULL, hw = hu, hidx = hu, hm = hu;
      for (int i = 0; i < u.size; i++) hu = fnvf(hu, u.data[i]);
      const std::vector<WeightedVertex> &wv = h.weightedVerticesVec[s];
      for (unsigned int v = 0; v < wv.size(); v++) {
        hw = fnvi(hw, wv[v].vertexID); hw = fnvi(hw, wv[v].bones.size());
        for (unsigned int b = 0; b < wv[v].bones.size(); b++) { hw = fnvi(hw, wv[v].bones[b].jointID); hw = fnvf(hw, wv[v].bones[b].weight); }
      }
      MaterializedTriangleMesh &m = meshes[s];
      for (unsigned int i = 0; i < m.indices.size(); i++) hidx = fnvi(hidx, m.indices[i]);
      for (int i = 0; i < m.verticesDataSize; i++) hm = fnvf(hm, m.vertices[i]);
      printf("sub;%i;%u;%u;%u;%016llx;%016llx;%016llx;%016llx\n", hi, s, (unsigned int)wv.size(), (unsigned int)m.indices.size(),
             (unsigned long long)hu, (unsigned long long)hw, (unsigned long long)hidx, (unsigned long long)hm);
      int uniqueElementOffset = u.size / GetTriangleMeshElementCount();
      for (unsigned int v = 0; v < wv.size(); v += 13) {
        printf("wv;%i;%u;%i;%u", hi, s, wv[v].vertexID, (unsigned int)wv[v].bones.size());
        for (unsigned int b = 0; b < wv[v].bones.size(); b++) { printf(";%i", wv[v].bones[b].jointID); F(wv[v].bones[b].weight); }
        printf("\n");
        printf("uv;%i;%u;%i", hi, s, wv[v].vertexID);
        for (int e = 0; e < 5; e++) for (int c = 0; c < 3; c++) F(u.data[wv[v].vertexID * 3 + e * uniqueElementOffset + c]);
        printf("\n");
      }
    }
  }
  return 0;
}
