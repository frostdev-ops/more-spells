// SPDX-License-Identifier: MIT
// Offline animation bake. c++ -O3 -std=c++17 tools/orbital-rocks.cpp -lpng -o /tmp/rocks
// Run from the project root. Kiln plays the two 64-frame rotations on airborne fragments.
#include <algorithm>
#include <cmath>
#include <cstdio>
#include <vector>
#include <png.h>

struct V {
    double x,y,z;
    V operator+(V b) const { return {x+b.x,y+b.y,z+b.z}; }
    V operator-(V b) const { return {x-b.x,y-b.y,z-b.z}; }
    V operator*(double a) const { return {x*a,y*a,z*a}; }
};
double dot(V a,V b) { return a.x*b.x+a.y*b.y+a.z*b.z; }
V normal(V a) { return a*(1/std::sqrt(dot(a,a))); }
V turn(V v, V axis, double angle) {
    V cross{axis.y*v.z-axis.z*v.y,axis.z*v.x-axis.x*v.z,axis.x*v.y-axis.y*v.x};
    return v*std::cos(angle)+cross*std::sin(angle)+axis*(dot(axis,v)*(1-std::cos(angle)));
}
double sat(double a) { return std::clamp(a,0.,1.); }
struct Plane { V n; double height; };
struct Chip {
    V offset;
    std::vector<Plane> planes;
    Chip(V center, V radius, double phase):offset(center) {
        for(int i=0;i<23;i++) {
            double y=(2*i+1)/23.-1, a=i*2.399963+phase, r=std::sqrt(1-y*y);
            V n{r*std::cos(a)/radius.x,y/radius.y,r*std::sin(a)/radius.z};
            planes.push_back({n,.88+.14*std::sin(i*39.73+phase)});
        }
    }
    // Intersect a camera ray with all cut planes of this shard.
    bool hit(V eye,V dir,double &depth,V &face) const {
        double lo=0,hi=depth;
        V f{};
        for(auto &plane:planes) {
            double s=dot(plane.n,dir), b=plane.height-dot(eye-offset,plane.n);
            if(std::abs(s)<1e-9) { if(b<0) return false; continue; }
            if(s<0) {
                if(b/s>lo) { lo=b/s; f=plane.n; }
            } else hi=std::min(hi,b/s);
            if(lo>=hi) return false;
        }
        face=normal(f); depth=lo;
        return true;
    }
};
constexpr int tile=128, size=8*tile;
void bake(const char *file, bool shale) {
    std::vector<Chip> mass;
    if(shale) {
        mass.emplace_back(V{0,0,0}, V{.76,.32,.52},1.);
        mass.emplace_back(V{.18,.23,-.04},V{.52,.19,.34},4.);
        mass.emplace_back(V{-.35,-.17,.07}, V{.42,.19,.32},3.);
    } else {
        mass.emplace_back(V{-.13,.06,0}, V{.67,.68,.64},2.);
        mass.emplace_back(V{.32,-.15,.04}, V{.51,.47,.49},7.);
        mass.emplace_back(V{.1,.23,-.3}, V{.38,.47,.38},3.);
    }
    std::vector<unsigned char> pixels(size*size*4);
    V axis=normal(shale?V{.66,.32,-.28}:V{-.36,.74,.15});
    for(int frame=0;frame<64;frame++) {
        double angle=6.283185307179586*frame/64;
        V dir=turn({0,0,-1},axis,-angle);
        for(int y=0;y<tile;y++) for(int x=0;x<tile;x++) {
            int n=0;
            V rgb{};
            for(int k=0;k<4;k++) {
                double u=(2*x+.5+(k&1))/tile-1, v=1-(2*y+.5+(k>>1))/tile;
                V eye=turn({u,v,2},axis,-angle),face{};
                double depth=5;
                for(auto &chip:mass) chip.hit(eye,dir,depth,face);
                if(depth==5) continue;
                V p=eye+dir*depth, world=turn(face,axis,angle);
                double stone=std::sin(37*p.x+13*p.y)*std::cos(56*p.z-17*p.y);
                double strata=11*p.y+4*p.x+std::sin(5*p.z)+.13*stone;
                double cracks=std::abs(std::sin(strata))+.27*std::abs(std::sin(6*p.z+3*p.x));
                double hot=std::pow(sat(1-cracks*2.25),3);
                double key=sat(dot(world,normal({.5,.85,.35})));
                double back=sat(dot(world,normal({-.48,-.78,-.28})));
                double rim=std::pow(sat(1-world.z),3);
                double albedo=.83+.13*stone+.12*std::cos(strata);
                rgb=rgb+(V{35,30,37}+V{97,102,114}*key)*albedo
                       + V{224,83,24}*(back+.73*rim)+V{420,152,33}*hot;
                n++;
            }
            if(!n) continue;
            int i=4*((frame/8*tile+y)*size+frame%8*tile+x);
            auto byte=[&](double c){return static_cast<unsigned char>(std::clamp(c/n,0.,255.));};
            pixels[i]=byte(rgb.x); pixels[i+1]=byte(rgb.y); pixels[i+2]=byte(rgb.z);
            pixels[i+3]=255*n/4;
        }
    }
    png_image out{};
    out.version=PNG_IMAGE_VERSION; out.width=size; out.height=size; out.format=PNG_FORMAT_RGBA;
    if(!png_image_write_to_file(&out,file,0,pixels.data(),0,nullptr)) {
        std::fprintf(stderr,"%s\n",out.message);
        std::exit(1);
    }
}
int main() {
    bake("vfx/orbital-basalt.png",false);
    bake("vfx/orbital-shale.png",true);
}
