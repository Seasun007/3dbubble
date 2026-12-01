export default function getStyle(data) {
    return {
        container: {
            width: data.width,
            height: data.height,
            borderRadius: 12,
           // paddingLeft: data.width * 0.02,
           // paddingRight: data.width * 0.02,
        },
        rankList: {
            width: data.width,
            height: data.height,
        },
        list: {
            width: data.width,
            height: data.height,
        },
        listItem: {
            position: 'relative',
            width: data.width,
            height: 180,
            flexDirection: 'row',
            alignItems: 'center',
            marginTop: 2,
        },
        rankBg: {
            position: 'absolute',
            top: 0,
            left: 0,
            width: data.width,
            height: 180,
        },
        rankMark: {
          position: 'absolute',
          top: -5, // 计算居中位置
          left: data.width * 0.04,
          width: 110,
          height: 126,
      },
      rankNum: {
        position: 'absolute',
        top: ((data.height / 2 / 3) - (data.height / 2 / 3) * 0.35) / 2,
        left: -data.width * 0.075,
        width: data.width * 0.35,
        height: (data.height / 2 / 3) * 0.4,
        textAlign: 'center',
        lineHeight:(data.height / 2 / 3) * 0.4,
        fontSize: 60,
        textOverflow: 'ellipsis',
        color: '#FEE299',
        fontWeight: 'bold', // 添加加粗样式
        textShadow: '0px 0px 6px #A1522F, 0px 0px 6px #A1522F, 0px 0px 6px #A1522F, 0px 0px 6px #A1522F', // 四周描边
    },
        rankAvatarBg: {
          position: 'absolute',
          top: (data.height / 2 / 3) * 0.1,
          left: data.width * 0.08 + (data.height / 2 / 3) * 0.55 + 4, 
          width: (data.height / 2 / 3) * 0.85,
          height: (data.height / 2 / 3) * 0.85,
        },
        rankAvatar: {
          position: 'absolute',
          top: (data.height / 2 / 3) * 0.1 + ((data.height / 2 / 3) * 0.85 - (data.height / 2 / 3) * 0.75) / 2,
          left: data.width * 0.08 + (data.height / 2 / 3) * 0.55 + ((data.height / 2 / 3) * 0.85 - (data.height / 2 / 3) * 0.75) / 2,
          width: (data.height / 2 / 3) * 0.75, // 放大！
          height: (data.height / 2 / 3) * 0.75, // 放大！
          borderRadius: data.width * 0.02, 
        },
        rankNameView: {
          position: 'absolute',
          // 明确指定名字区域的位置，在头像右侧固定距离
          left: data.width * 0.08 + (data.height / 2 / 3) * 1.55, 
          top: 0,
          width: data.width * 0.3, // 名字区域宽度
          height: data.height / 2 / 3,
        },
        rankName: {
          position: 'absolute',
          // 【关键修改】：使用居中公式，移除原来的 top: 0.14
          top: ((data.height / 2 / 3) - (data.height / 2 / 3) * 0.4) / 2 + 10 ,
          left: 0,
          width: '100%', // 充满 rankNameView 的宽度
          height: (data.height / 2 / 3) * 0.4,
          textAlign: 'left', 
          verticalAlign: 'center',
          textOverflow: 'ellipsis',
          whiteSpace: 'nowrap',
          fontSize: 42,
          fontWeight: '700',
          color: '#B66631',
        },
        rankScoreTip: {
          position: 'absolute',
          top: (data.height / 2 / 3) * 0.04,      // 顶部稍微往下压一点点，对齐框的上半部分
          right: data.width * 0.05,               // 调整整体靠右的距离 (0.17 能稍微往左靠一点点，落在框内)
          width: data.width * 0.25,               // 保持宽度一致
          height: (data.height / 2 / 3) * 0.35,
          lineHeight: (data.height / 2 / 3) * 0.35,
          textAlign: 'center',
          fontSize: 30,                           // 字体稍微调大一点，避免太细
          fontWeight: '600',
          color: '#CB9569',
        },
        rankScoreVal: {
          position: 'absolute',
          bottom: (data.height / 2 / 3) * 0.3,    // 底部稍微往上抬一点，对齐框的下半部分
          right: data.width * 0.05,               // 和上面的 Tip 保持同样的右偏移 (对齐)
          width: data.width * 0.25,               // 宽度一致
          height: (data.height / 2 / 3) * 0.45,
          lineHeight: (data.height / 2 / 3) * 0.45,
          textAlign: 'center',
          fontSize: 50,                           // 数字加大！与上方文字形成视觉大小差
          fontWeight: 'bold',
          color: '#B66631',
        },
    };
}
